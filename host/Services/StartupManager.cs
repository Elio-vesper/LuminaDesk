using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Win32;

namespace LuminaDesk.Services;

public static class StartupManager
{
    // Only the per-SID task is created now. Never change Explorer's global startup policy.
    public const string FastTaskName = "LuminaDesk_InstantBoot"; // v1.2.0 legacy shared name
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
    private static readonly SemaphoreSlim Writer = new(1);
    private const string Watchdog = "--watchdog";

    public static bool IsEnabled() => IsEnabledAsync().GetAwaiter().GetResult();
    public static void SetEnabled(bool enabled, string? explicitExePath = null) =>
        SetEnabledAsync(enabled, explicitExePath).GetAwaiter().GetResult();

    private sealed record Identity(string Sid, string User, string Exe)
    {
        public string TaskName => "LuminaDesk_Logon_" + Sid;
    }

    private static Identity Current(string? exe = null)
    {
        using var account = WindowsIdentity.GetCurrent();
        return new(account.User?.Value ?? throw new InvalidOperationException("No Windows user SID."),
            account.Name, Path.GetFullPath(exe ?? Environment.ProcessPath ?? throw new InvalidOperationException("No executable path.")));
    }

    internal sealed record Entry(string Path, bool Enabled)
    {
        public bool Runs(string exe) => Enabled && SamePath(Path, exe) && File.Exists(exe);
    }

    private sealed record Registration(Entry? Canonical, Entry? LegacyTask, Entry? Run, Entry? Link)
    {
        public bool Active(string exe) => new[] { Canonical, LegacyTask, Run, Link }.Any(e => e?.Runs(exe) == true);
        public bool HasLegacy => LegacyTask is not null || Run is not null || Link is not null;
    }

    internal static bool SamePath(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        try { return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static bool IsOwnedExe(string path, string currentExe) =>
        SamePath(path, currentExe) || (Path.IsPathFullyQualified(path) &&
        Path.GetFileNameWithoutExtension(path).StartsWith("LuminaDesk", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase));

    internal static Entry? ParseTask(string xml, string sid, string user, string exe)
    {
        if (string.IsNullOrWhiteSpace(xml)) return null;
        var root = XDocument.Parse(xml).Root ?? throw new InvalidDataException("Invalid startup task XML.");
        var ns = root.Name.Namespace;
        var principals = root.Element(ns + "Principals")?.Elements(ns + "Principal").ToArray();
        var actions = root.Element(ns + "Actions")?.Elements().ToArray();
        var trigger = root.Element(ns + "Triggers")?.Elements(ns + "LogonTrigger").FirstOrDefault();
        if (principals?.Length != 1 || actions?.Length != 1 || actions[0].Name != ns + "Exec" || trigger is null) return null;
        var principal = (string?)principals[0].Element(ns + "UserId") ?? "";
        if (!principal.Equals(sid,StringComparison.OrdinalIgnoreCase) && !principal.Equals(user,StringComparison.OrdinalIgnoreCase)) return null;
        var triggerUser = ((string?)trigger.Element(ns + "UserId") ?? "").Trim();
        if (triggerUser.Length != 0 && !triggerUser.Equals(sid,StringComparison.OrdinalIgnoreCase) && !triggerUser.Equals(user,StringComparison.OrdinalIgnoreCase)) return null;
        string path = ((string?)actions[0].Element(ns + "Command") ?? "").Trim().Trim('"');
        if (!IsOwnedExe(path,exe) || ((string?)actions[0].Element(ns + "Arguments"))?.Trim() != Watchdog) return null;
        bool enabled = (bool?)root.Element(ns + "Settings")?.Element(ns + "Enabled") != false &&
                       (bool?)trigger.Element(ns + "Enabled") != false;
        return new(path, enabled);
    }

    internal static Entry? ParseRun(string? command, string exe, bool permitted)
    {
        if (command is null || !command.TrimEnd().EndsWith(" " + Watchdog, StringComparison.OrdinalIgnoreCase)) return null;
        string path = command.TrimEnd()[..^(" " + Watchdog).Length].Trim().Trim('"');
        return IsOwnedExe(path, exe) ? new(path, permitted) : null;
    }

    private static bool ApprovedToStart(string type, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Approved + "\\" + type);
        var value = key?.GetValue(name) as byte[];
        return value is not { Length: > 0 } || (value[0] & 1) == 0;
    }

    private static string ShortcutPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "LuminaDesk.lnk");

    // Task Scheduler exposes FileNotFound as an HRESULT independent of Windows' UI language.
    // Isolate COM (including .lnk lookup) outside the UI and outside this process's lifetime.
    private const string ProbeScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        try {
          $svc = New-Object -ComObject Schedule.Service
          $svc.Connect()
          $root = $svc.GetFolder('\')
          function Read-TaskXml([string]$name) {
            try { return $root.GetTask($name).Xml }
            catch {
              $e = $_.Exception
              while ($null -ne $e) {
                if ($e.HResult -eq -2147024894 -or $e.HResult -eq -2147024893) { return '' }
                $e = $e.InnerException
              }
              throw
            }
          }
          $link = ''; $argsText = ''
          if ([IO.File]::Exists($env:LUMINADESK_PROBE_SHORTCUT)) {
            $sc = (New-Object -ComObject WScript.Shell).CreateShortcut($env:LUMINADESK_PROBE_SHORTCUT)
            $link = [string]$sc.TargetPath; $argsText = [string]$sc.Arguments
          }
          [Console]::Write((@{ Canonical=(Read-TaskXml $env:LUMINADESK_PROBE_TASK); Legacy=(Read-TaskXml 'LuminaDesk_InstantBoot'); Link=$link; Arguments=$argsText } | ConvertTo-Json -Compress))
        } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }
        """;

    private static async Task<Registration> ReadAsync(Identity id, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"));
        foreach (var a in new[] {"-NoLogo","-NoProfile","-NonInteractive","-Command",ProbeScript}) psi.ArgumentList.Add(a);
        psi.Environment["LUMINADESK_PROBE_TASK"] = id.TaskName;
        psi.Environment["LUMINADESK_PROBE_SHORTCUT"] = ShortcutPath;
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        var json = await RunHelperAsync(psi, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        string Read(string k) => doc.RootElement.GetProperty(k).GetString() ?? "";
        var canonicalXml = Read("Canonical");
        var canonical = ParseTask(canonicalXml,id.Sid,id.User,id.Exe);
        if (!string.IsNullOrEmpty(canonicalXml) && canonical is null)
            throw new InvalidOperationException("The startup task name is occupied by an unrelated task; it was not changed.");
        var legacy = ParseTask(Read("Legacy"),id.Sid,id.User,id.Exe);
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        var run = ParseRun(key?.GetValue("LuminaDesk") as string,id.Exe,ApprovedToStart("Run","LuminaDesk"));
        string linkTarget = Read("Link");
        Entry? link = Read("Arguments").Trim() == Watchdog && IsOwnedExe(linkTarget,id.Exe)
            ? new(linkTarget,ApprovedToStart("StartupFolder","LuminaDesk.lnk")) : null;
        return new(canonical, legacy, run, link);
    }

    public static async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        var id = Current();
        var state = await ReadAsync(id,cancellationToken).ConfigureAwait(false);
        return state.Active(id.Exe);
    }

    public static Task SetEnabledAsync(bool enabled, string? explicitExePath = null, CancellationToken cancellationToken = default) =>
        ChangeAsync(enabled, explicitExePath, migrateOnly: false, cancellationToken);

    public static Task MigrateLegacyIfEnabledAsync(CancellationToken cancellationToken = default) =>
        ChangeAsync(true, null, migrateOnly: true, cancellationToken);

    private static async Task ChangeAsync(bool enabled, string? path, bool migrateOnly, CancellationToken cancellationToken)
    {
        await Writer.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var id = Current(path);
            var old = await ReadAsync(id,cancellationToken).ConfigureAwait(false);
            if (migrateOnly && (!old.HasLegacy || !old.Active(id.Exe) || old.Canonical is { Enabled:false })) return;
            if (enabled)
            {
                if (!File.Exists(id.Exe)) throw new FileNotFoundException("Startup executable does not exist.",id.Exe);
                if (old.Canonical?.Runs(id.Exe) != true)
                {
                    var temp = Path.Combine(Path.GetTempPath(), $"lumina-task-{Guid.NewGuid():N}.xml");
                    try
                    {
                        await File.WriteAllTextAsync(temp,BuildFastLogonTaskXml(id.Exe,id.Sid),Encoding.Unicode,cancellationToken).ConfigureAwait(false);
                        await SchtasksAsync(new[]{"/Create","/TN",id.TaskName,"/XML",temp,"/F"},cancellationToken).ConfigureAwait(false);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                    var installed = await ReadAsync(id,cancellationToken).ConfigureAwait(false);
                    if (installed.Canonical?.Runs(id.Exe) != true) throw new IOException("Task registration failed readback; older startup entries were kept.");
                }
            }
            else if (old.Canonical is not null)
                await SchtasksAsync(new[]{"/Delete","/TN",id.TaskName,"/F"},cancellationToken).ConfigureAwait(false);

            if (old.LegacyTask is not null) await SchtasksAsync(new[]{"/Delete","/TN",FastTaskName,"/F"},cancellationToken).ConfigureAwait(false);
            if (old.Run is not null)
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable:true);
                if (ParseRun(key?.GetValue("LuminaDesk") as string,id.Exe,true) is not null)
                    key?.DeleteValue("LuminaDesk",throwOnMissingValue:false);
            }
            if (old.Link is not null && File.Exists(ShortcutPath)) File.Delete(ShortcutPath);

            var actual = await ReadAsync(id,cancellationToken).ConfigureAwait(false);
            if (actual.HasLegacy || (enabled ? actual.Canonical?.Runs(id.Exe) != true : actual.Canonical is not null))
                throw new IOException("The requested startup registration could not be verified.");
        }
        finally { Writer.Release(); }
    }

    private static Task<string> SchtasksAsync(string[] args,CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"schtasks.exe"));
        foreach(var arg in args) psi.ArgumentList.Add(arg);
        return RunHelperAsync(psi,ct);
    }

    internal static async Task<string> RunHelperAsync(ProcessStartInfo psi, CancellationToken cancellationToken,
        int timeoutMs = 5000)
    {
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        var ct = timeout.Token;
        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(psi) ?? throw new IOException("Failed to start startup helper.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var error = process.StandardError.ReadToEndAsync(ct);
            await Task.WhenAll(output,error,process.WaitForExitAsync(ct)).WaitAsync(ct).ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Startup helper exited {process.ExitCode}: {(await error.ConfigureAwait(false)).Trim()}");
            return await output.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree:true); } catch (InvalidOperationException) { }
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException("Windows startup registration did not respond in time.");
        }
    }

    public static string BuildFastLogonTaskXml(string exePath, string userId, bool elevated = false, bool useWatchdog = true)
    {
        var escapedExe = SecurityElement.Escape(exePath) ?? exePath;
        var workDir = Path.GetDirectoryName(exePath) ?? "";
        var escapedDir = SecurityElement.Escape(workDir) ?? workDir;
        var escapedUser = SecurityElement.Escape(userId) ?? userId;
        var runLevel = elevated ? "HighestAvailable" : "LeastPrivilege";
        var priority = elevated ? 2 : 4;
        var argsTag = useWatchdog ? "\n                  <Arguments>--watchdog</Arguments>" : "";

        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Launch LuminaDesk immediately at Windows logon with the current user's logon task.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{escapedUser}</UserId>
                  <Delay>PT1S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{escapedUser}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>{runLevel}</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>false</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <RestartOnFailure>
                  <Interval>PT1M</Interval>
                  <Count>3</Count>
                </RestartOnFailure>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>{priority}</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{escapedExe}</Command>{argsTag}
                  <WorkingDirectory>{escapedDir}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

}
