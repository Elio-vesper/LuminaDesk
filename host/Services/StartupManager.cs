using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace LuminaDesk.Services;

public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "LuminaDesk";
    public const string FastTaskName = "LuminaDesk_InstantBoot";

    public static bool IsEnabled()
    {
        if (IsFastTaskRegistered()) return true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(ValueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled, string? explicitExePath = null)
    {
        var exePath = explicitExePath ?? Environment.ProcessPath;
        if (enabled)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return;
            // Prefer zero-delay Task Scheduler Logon Trigger (bypasses Windows 11's ~10s HKCU\Run delay).
            bool taskOk = TryRegisterFastLogonTask(exePath);
            if (taskOk)
            {
                RemoveRunKey();
            }
            else
            {
                WriteRunKey(exePath);
            }
        }
        else
        {
            TryDeleteFastLogonTask();
            RemoveRunKey();
        }
    }

    public static string BuildFastLogonTaskXml(string exePath, string userId)
    {
        var escapedExe = SecurityElement.Escape(exePath) ?? exePath;
        var workDir = Path.GetDirectoryName(exePath) ?? "";
        var escapedDir = SecurityElement.Escape(workDir) ?? workDir;
        var escapedUser = SecurityElement.Escape(userId) ?? userId;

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
                  <Delay>PT0S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{escapedUser}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>false</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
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
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>"{escapedExe}"</Command>
                  <WorkingDirectory>{escapedDir}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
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
            key?.SetValue(ValueName, $"\"{exePath}\"");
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
