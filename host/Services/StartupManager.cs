using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace LuminaDesk.Services;

public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string SerializeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";
    private const string ValueName = "LuminaDesk";
    private const string StartupShortcutName = "LuminaDesk.lnk";
    public const string FastTaskName = "LuminaDesk_InstantBoot";

    public static bool IsEnabled()
    {
        // Check fast local registry & Startup shortcut first (<1ms, zero subprocess spawn).
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(ValueName) as string;
            if (!string.IsNullOrWhiteSpace(val)) return true;
        }
        catch { }

        try
        {
            var lnk = GetStartupShortcutPath();
            if (!string.IsNullOrEmpty(lnk) && File.Exists(lnk)) return true;
        }
        catch { }

        return IsFastTaskRegistered();
    }

    public static void SetEnabled(bool enabled, string? explicitExePath = null)
    {
        var exePath = explicitExePath ?? Environment.ProcessPath;
        if (enabled)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return;
            // Triple-belt zero-delay startup (deduplicated in ~2ms by Program.cs single-instance Mutex):
            // 1. HKCU\Run + Explorer\Serialize StartupDelayInMSec=0 (eliminates Windows 11's 10s Run delay!)
            // 2. User Startup folder shortcut (honored across Cold Boot, Restart, AND Fast Startup/Hiberboot!)
            // 3. Task Scheduler LogonTrigger with Parallel policy + RestartOnFailure
            WriteZeroStartupDelayPolicy();
            WriteRunKey(exePath);
            TryWriteStartupShortcut(exePath);
            TryRegisterFastLogonTask(exePath);
        }
        else
        {
            TryDeleteFastLogonTask();
            RemoveRunKey();
            TryDeleteStartupShortcut();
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
                <Description>Launch LuminaDesk immediately at Windows logon with zero startup delay.</Description>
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
                <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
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
                  <Command>"{escapedExe}"</Command>{argsTag}
                  <WorkingDirectory>{escapedDir}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static string GetStartupShortcutPath()
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        return string.IsNullOrWhiteSpace(dir) ? "" : Path.Combine(dir, StartupShortcutName);
    }

    private static void WriteZeroStartupDelayPolicy()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(SerializeKeyPath, writable: true);
            key?.SetValue("StartupDelayInMSec", 0, RegistryValueKind.DWord);
            key?.SetValue("WaitForIdleState", 0, RegistryValueKind.DWord);
        }
        catch { }
    }

    private static void TryWriteStartupShortcut(string exePath)
    {
        var lnkPath = GetStartupShortcutPath();
        if (string.IsNullOrEmpty(lnkPath)) return;
        object? shell = null;
        object? sc = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            shell = Activator.CreateInstance(shellType);
            if (shell is null) return;
            sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (sc is null) return;
            var scType = sc.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { exePath });
            scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { "--watchdog" });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exePath) ?? "" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "LuminaDesk Desktop Suite" });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }
        catch { }
        finally
        {
            if (sc is not null && Marshal.IsComObject(sc)) Marshal.FinalReleaseComObject(sc);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }

    private static void TryDeleteStartupShortcut()
    {
        try
        {
            var lnkPath = GetStartupShortcutPath();
            if (!string.IsNullOrEmpty(lnkPath) && File.Exists(lnkPath))
            {
                File.Delete(lnkPath);
            }
        }
        catch { }
    }

    private static bool IsFastTaskRegistered()
    {
        try
        {
            var (code, _) = RunSchtasks($"/Query /TN \"{FastTaskName}\"");
            return code == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryRegisterFastLogonTask(string exePath)
    {
        string? tmpXml = null;
        try
        {
            var userId = WindowsIdentity.GetCurrent().Name;
            if (string.IsNullOrWhiteSpace(userId)) return false;
            var xml = BuildFastLogonTaskXml(exePath, userId);
            tmpXml = Path.Combine(Path.GetTempPath(), $"lumina-task-{Guid.NewGuid():N}.xml");
            File.WriteAllText(tmpXml, xml, Encoding.Unicode);
            var (code, _) = RunSchtasks($"/Create /TN \"{FastTaskName}\" /XML \"{tmpXml}\" /F");
            return code == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (tmpXml is not null)
            {
                try { File.Delete(tmpXml); } catch { }
            }
        }
    }

    private static void TryDeleteFastLogonTask()
    {
        try
        {
            RunSchtasks($"/Delete /TN \"{FastTaskName}\" /F");
        }
        catch { }
    }

    private static (int ExitCode, string Output) RunSchtasks(string args)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        proc.Start();
        var stdout = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(4000);
        return (proc.HasExited ? proc.ExitCode : -1, stdout);
    }

    private static void WriteRunKey(string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            key?.SetValue(ValueName, $"\"{exePath}\" --watchdog");
        }
        catch { }
    }

    private static void RemoveRunKey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
    }
}
