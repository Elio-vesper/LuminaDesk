# Optional Administrator Installer: upgrades LuminaDesk's logon task to HighestAvailable + Priority 2
# (identical to Seelen UI's privileged fast boot: zero UAC prompt on login + able to focus elevated apps).
param(
    [string]$ExePath = "D:\Apps\LuminaDesk\LuminaDesk.exe"
)

$ErrorActionPreference = 'Stop'

# Self-elevate if not already running as Administrator
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -ExePath `"$ExePath`""
    exit 0
}

if (-not (Test-Path $ExePath)) {
    throw "LuminaDesk executable not found at: $ExePath"
}

$workDir = Split-Path $ExePath -Parent
$userId = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name

# Zero Windows 11 HKCU\Run startup delay + triple-belt fallback
New-Item -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize' -Force | Out-Null
New-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize' -Name 'StartupDelayInMSec' -Value 0 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize' -Name 'WaitForIdleState' -Value 0 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'LuminaDesk' -Value "`"$ExePath`" --watchdog" -PropertyType String -Force | Out-Null

$xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Launch LuminaDesk supervisor immediately at Windows logon with elevated priority.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>$userId</UserId>
      <Delay>PT0S</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$userId</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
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
    <Priority>2</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>"$ExePath"</Command>
      <Arguments>--watchdog</Arguments>
      <WorkingDirectory>$workDir</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@

$tmpXml = Join-Path $env:TEMP 'luminadesk-elevated-boot.xml'
[System.IO.File]::WriteAllText($tmpXml, $xml, [System.Text.Encoding]::Unicode)
try {
    schtasks /Create /TN "LuminaDesk_InstantBoot" /XML "$tmpXml" /F
    if ($LASTEXITCODE -ne 0) { throw "Failed to register elevated logon task (exit $LASTEXITCODE)" }
    Write-Host "SUCCESS: LuminaDesk elevated high-priority boot (HighestAvailable, Priority=2, --watchdog) is now active!" -ForegroundColor Green
} finally {
    Remove-Item $tmpXml -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Seconds 2
