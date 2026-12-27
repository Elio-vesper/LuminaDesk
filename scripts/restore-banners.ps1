param(
    [string]$BackupPath = (Join-Path $env:APPDATA "LuminaDesk\backup-banners.json")
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $BackupPath)) {
    Write-Output "No backup file found at $BackupPath"
    exit 0
}

$regBase = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings"
$backup = Get-Content $BackupPath -Raw -Encoding UTF8 | ConvertFrom-Json

foreach ($prop in $backup.PSObject.Properties) {
    $appId = $prop.Name
    $entry = $prop.Value
    $keyPath = Join-Path $regBase $appId

    if (-not $entry.Existed) {
        if (Test-Path $keyPath) { Remove-Item -Path $keyPath -Recurse -Force }
        Write-Output "Removed created key: $appId"
        continue
    }

    if (-not (Test-Path $keyPath)) { New-Item -Path $keyPath -Force | Out-Null }
    foreach ($field in @("Enabled", "ShowInActionCenter", "ShowBanner")) {
        $val = $entry.$field
        if ($null -eq $val) {
            Remove-ItemProperty -Path $keyPath -Name $field -ErrorAction SilentlyContinue
        } else {
            Set-ItemProperty -Path $keyPath -Name $field -Type DWord -Value ([int]$val)
        }
    }
    Write-Output "Restored notification banner settings for: $appId"
}
