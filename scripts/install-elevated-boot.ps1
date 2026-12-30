# Kept for compatibility; uses the same verified, current-user task as Settings.
# No elevation, external downloads, or Explorer-wide registry changes.
[CmdletBinding()]
param(
    [string]$ExePath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'LuminaDesk.exe'),
    [switch]$CheckOnly
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ExePath -PathType Leaf)) {
    throw "LuminaDesk executable not found. Extract the complete ZIP first: $ExePath"
}
$ExePath = (Resolve-Path -LiteralPath $ExePath).ProviderPath
if ($CheckOnly) { Write-Output $ExePath; return }
$psi = [Diagnostics.ProcessStartInfo]::new()
$psi.FileName = $ExePath
$psi.Arguments = '--enable-startup'
$psi.WorkingDirectory = [IO.Path]::GetDirectoryName($ExePath)
$psi.UseShellExecute = $false
$p = [Diagnostics.Process]::Start($psi)
try {
    if (-not $p.WaitForExit(45000)) { throw 'No confirmation received; check Settings before retrying.' }
    if ($p.ExitCode -ne 0) { throw "Could not verify startup registration (exit $($p.ExitCode))." }
    Write-Output 'LuminaDesk startup registered and verified for the current user.'
} finally { $p.Dispose() }
