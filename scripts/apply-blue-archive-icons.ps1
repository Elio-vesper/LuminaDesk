param(
    [switch]$Restore,
    [string]$IconDir = (Join-Path $env:LOCALAPPDATA "LuminaDesk\archive-icons"),
    [string]$BackupPath = (Join-Path $env:APPDATA "LuminaDesk\backup-archive-icons.json")
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class ShellIconRefresh {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
"@

function New-BlueArchiveIco {
    param([string]$OutPath, [string]$Label)
    $bmp = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    function Add-RoundedRect([System.Drawing.RectangleF]$rect, [float]$r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $r * 2
        $p.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
        $p.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
        $p.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
        $p.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
        $p.CloseFigure()
        return $p
    }

    # Soft drop shadow
    $shadowPath = Add-RoundedRect (New-Object System.Drawing.RectangleF 36, 26, 184, 214) 36
    $shadowBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(46, 0, 42, 108))
    $g.FillPath($shadowBrush, $shadowPath)

    # macOS Sonoma Blue Archive Body
    $bodyRect = New-Object System.Drawing.RectangleF 36, 18, 184, 214
    $bodyPath = Add-RoundedRect $bodyRect 36
    $bodyBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $bodyRect, ([System.Drawing.Color]::FromArgb(255, 102, 200, 255)), ([System.Drawing.Color]::FromArgb(255, 0, 122, 255)), 90
    $g.FillPath($bodyBrush, $bodyPath)

    $rimPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(120, 255, 255, 255)), 4
    $g.DrawPath($rimPen, $bodyPath)

    # Zipper track
    $trackPath = Add-RoundedRect (New-Object System.Drawing.RectangleF 118, 22, 20, 104) 8
    $trackBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(72, 10, 40, 95))
    $g.FillPath($trackBrush, $trackPath)

    $toothBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(238, 236, 248, 255))
    for ($i = 0; $i -lt 7; $i++) {
        $y = 32 + ($i * 12)
        $x = if ($i % 2 -eq 0) { 121 } else { 127 }
        $g.FillRectangle($toothBrush, $x, $y, 8, 6)
    }

    # Zipper pull clasp
    $pullPath = Add-RoundedRect (New-Object System.Drawing.RectangleF 108, 110, 40, 44) 12
    $pullBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF 108, 110, 40, 44), ([System.Drawing.Color]::FromArgb(255, 246, 251, 255)), ([System.Drawing.Color]::FromArgb(255, 206, 232, 255)), 90
    $g.FillPath($pullBrush, $pullPath)
    $holeBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0, 114, 245))
    $g.FillEllipse($holeBrush, 122, 134, 12, 12)

    # Crisp white format pill badge
    $pillPath = Add-RoundedRect (New-Object System.Drawing.RectangleF 64, 168, 128, 44) 22
    $pillBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(240, 255, 255, 255))
    $g.FillPath($pillBrush, $pillPath)

    $font = New-Object System.Drawing.Font "Segoe UI", 24, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $txtBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0, 98, 214))
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $g.DrawString($Label, $font, $txtBrush, (New-Object System.Drawing.RectangleF 64, 169, 128, 44), $sf)

    # Encode as modern PNG-in-ICO (256x256 full alpha, supported natively by Windows Vista+)
    $pngStream = New-Object System.IO.MemoryStream
    $bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $pngStream.ToArray()

    $icoStream = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $icoStream
    $bw.Write([UInt16]0)   # reserved
    $bw.Write([UInt16]1)   # type = ICO
    $bw.Write([UInt16]1)   # count = 1
    $bw.Write([Byte]0)     # width 256
    $bw.Write([Byte]0)     # height 256
    $bw.Write([Byte]0)     # palette
    $bw.Write([Byte]0)     # reserved
    $bw.Write([UInt16]1)   # planes
    $bw.Write([UInt16]32)  # bpp
    $bw.Write([UInt32]$pngBytes.Length)
    $bw.Write([UInt32]22)  # offset
    $bw.Write($pngBytes)
    $bw.Flush()

    $dir = Split-Path -Parent $OutPath
    if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [System.IO.File]::WriteAllBytes($OutPath, $icoStream.ToArray())

    $bw.Dispose(); $icoStream.Dispose(); $pngStream.Dispose()
    $g.Dispose(); $bmp.Dispose()
}

if ($Restore) {
    if (-not (Test-Path $BackupPath)) {
        Write-Output "No archive icon backup found at $BackupPath"
        exit 0
    }
    $backup = Get-Content $BackupPath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($p in $backup.PSObject.Properties) {
        $regPath = "HKCU:\Software\Classes\$($p.Name)\DefaultIcon"
        if (-not $p.Value.Existed) {
            if (Test-Path $regPath) { Remove-Item -Path $regPath -Recurse -Force }
        } else {
            New-Item -Path $regPath -Force | Out-Null
            Set-ItemProperty -Path $regPath -Name "(default)" -Value $p.Value.Value
        }
        Write-Output "Restored DefaultIcon for $($p.Name)"
    }
    [ShellIconRefresh]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
    exit 0
}

$exts = @(
    @{ Ext = ".zip"; Label = "ZIP" },
    @{ Ext = ".7z";  Label = "7Z"  },
    @{ Ext = ".rar"; Label = "RAR" },
    @{ Ext = ".tar"; Label = "TAR" },
    @{ Ext = ".gz";  Label = "GZ"  }
)

$backup = @{}
if (Test-Path $BackupPath) {
    $existing = Get-Content $BackupPath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($p in $existing.PSObject.Properties) { $backup[$p.Name] = $p.Value }
}

foreach ($item in $exts) {
    $ext = $item.Ext
    $label = $item.Label
    $icoPath = Join-Path $IconDir ("macos_blue_" + $label.ToLowerInvariant() + ".ico")
    New-BlueArchiveIco -OutPath $icoPath -Label $label

    $progId = (Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\$ext\UserChoice" -ErrorAction SilentlyContinue).ProgId
    if (-not $progId) {
        $progId = (Get-ItemProperty "Registry::HKEY_CLASSES_ROOT\$ext" -ErrorAction SilentlyContinue)."(default)"
    }
    $progIds = New-Object System.Collections.Generic.HashSet[string] ([System.StringComparer]::OrdinalIgnoreCase)
    if ($progId) { [void]$progIds.Add($progId) }
    if ($ext -eq ".zip") { [void]$progIds.Add("CompressedFolder") }

    foreach ($pidKey in $progIds) {
        $hkcuIcon = "HKCU:\Software\Classes\$pidKey\DefaultIcon"
        if (-not $backup.ContainsKey($pidKey)) {
            if (Test-Path $hkcuIcon) {
                $backup[$pidKey] = @{ Existed = $true; Value = (Get-ItemProperty $hkcuIcon)."(default)" }
            } else {
                $backup[$pidKey] = @{ Existed = $false; Value = "" }
            }
        }
        New-Item -Path $hkcuIcon -Force | Out-Null
        Set-ItemProperty -Path $hkcuIcon -Name "(default)" -Value "$icoPath,0"
        Write-Output "Applied macOS Blue $label icon to HKCU:\Software\Classes\$pidKey\DefaultIcon"
    }
}

$backupDir = Split-Path -Parent $BackupPath
if ($backupDir) { New-Item -ItemType Directory -Force -Path $backupDir | Out-Null }
$backup | ConvertTo-Json -Depth 4 | Set-Content -Path $BackupPath -Encoding UTF8
[ShellIconRefresh]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
Write-Output "Blue archive icons applied and shell cache refreshed!"
