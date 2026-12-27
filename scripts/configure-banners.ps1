param(
    [string[]]$AppIds,
    [string]$BackupPath = (Join-Path $env:APPDATA "LuminaDesk\backup-banners.json")
)

$ErrorActionPreference = "Stop"

$presetMap = @{
    "wechat"      = @(
        "Microsoft.YourPhone_8wekyb3d8bbwe!App",
        "Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneNotifications_com.tencent.mm"
    )
    "qq"          = @(
        "QQ",
        "Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneNotifications_com.tencent.mobileqq"
    )
    "chatgpt"     = @("OpenAI.Codex_2p2nqsd0c76g0!App")
    "antigravity" = @("electron.app.Antigravity")
}

$targets = New-Object System.Collections.Generic.HashSet[string] ([System.StringComparer]::OrdinalIgnoreCase)

if ($AppIds -and $AppIds.Count -gt 0) {
    foreach ($id in $AppIds) {
        if ($presetMap.ContainsKey($id.ToLowerInvariant())) {
            foreach ($u in $presetMap[$id.ToLowerInvariant()]) { [void]$targets.Add($u) }
        } else {
            [void]$targets.Add($id)
        }
    }
} else {
    $cfgPath = Join-Path $env:APPDATA "LuminaDesk\config.json"
    if (Test-Path $cfgPath) {
        $cfg = Get-Content $cfgPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $apps = if ($cfg.notifications -and $cfg.notifications.primaryApps) { $cfg.notifications.primaryApps } else { @() }
        foreach ($app in ($apps | Where-Object { $_.enabled -eq $true })) {
            if ($app.matchType -eq "preset" -and $presetMap.ContainsKey($app.id.ToLowerInvariant())) {
                foreach ($u in $presetMap[$app.id.ToLowerInvariant()]) { [void]$targets.Add($u) }
            } elseif ($app.matchType -eq "umid" -and $app.umidPattern) {
                [void]$targets.Add($app.umidPattern)
            }
        }
    }
    if ($targets.Count -eq 0) {
        foreach ($list in $presetMap.Values) {
            foreach ($u in $list) { [void]$targets.Add($u) }
        }
    }
}

$regBase = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings"
$backup = @{}
if (Test-Path $BackupPath) {
    $existing = Get-Content $BackupPath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($p in $existing.PSObject.Properties) { $backup[$p.Name] = $p.Value }
}

foreach ($appId in $targets) {
    $keyPath = Join-Path $regBase $appId
    if (-not $backup.ContainsKey($appId)) {
        if (Test-Path $keyPath) {
            $props = Get-ItemProperty -Path $keyPath
            $backup[$appId] = @{
                Existed            = $true
                Enabled            = $props.Enabled
                ShowInActionCenter = $props.ShowInActionCenter
                ShowBanner         = $props.ShowBanner
            }
        } else {
            $backup[$appId] = @{ Existed = $false }
        }
    }

    if (-not (Test-Path $keyPath)) {
        New-Item -Path $keyPath -Force | Out-Null
    }
    Set-ItemProperty -Path $keyPath -Name "Enabled" -Type DWord -Value 1
    Set-ItemProperty -Path $keyPath -Name "ShowInActionCenter" -Type DWord -Value 1
    Set-ItemProperty -Path $keyPath -Name "ShowBanner" -Type DWord -Value 0
    Write-Output "Muted duplicate bottom-right banner for: $appId"
}

$backupDir = Split-Path -Parent $BackupPath
if ($backupDir) { New-Item -ItemType Directory -Force -Path $backupDir | Out-Null }
$backup | ConvertTo-Json -Depth 4 | Set-Content -Path $BackupPath -Encoding UTF8
Write-Output "Backup saved to: $BackupPath"
