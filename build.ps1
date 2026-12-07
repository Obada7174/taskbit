# Builds Taskbit with the C# compiler that ships with Windows (.NET Framework 4.x).
# Nothing to install. Output: dist\Taskbit\ and dist\Taskbit-windows.zip
#
#   powershell -ExecutionPolicy Bypass -File build.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fw\csc.exe")) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw 'csc.exe from .NET Framework 4.x was not found.' }

$build = Join-Path $root 'build'
$out = Join-Path $root 'dist\Taskbit'
Remove-Item -Recurse -Force (Join-Path $root 'dist') -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $build, $out | Out-Null

# ---------- icon: drawn here, so the repo has no binary assets ----------
Add-Type -AssemblyName System.Drawing
function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($size * 0.22)
    $s = [single]($size - 1)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r * 2, $r * 2, 180, 90)
    $path.AddArc($s - $r * 2, 0, $r * 2, $r * 2, 270, 90)
    $path.AddArc($s - $r * 2, $s - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc(0, $s - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point $size, $size), ([System.Drawing.Color]::FromArgb(59, 130, 246)), ([System.Drawing.Color]::FromArgb(29, 78, 216))
    $g.FillPath($brush, $path)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([single][Math]::Max(1.6, $size * 0.11))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $pts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($size * 0.27), ($size * 0.52)),
        (New-Object System.Drawing.PointF ($size * 0.44), ($size * 0.69)),
        (New-Object System.Drawing.PointF ($size * 0.74), ($size * 0.34)))
    $g.DrawLines($pen, $pts)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($sz in $sizes) { , (New-IconPng $sz) }
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Flush()
$icoPath = Join-Path $build 'taskbit.ico'
[System.IO.File]::WriteAllBytes($icoPath, $ico.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $build 'taskbit-256.png'), $pngs[-1])

# ---------- compile ----------
$common = @('/nologo', '/optimize+', '/codepage:65001', '/platform:anycpu', "/win32icon:$icoPath",
    '/r:System.Web.Extensions.dll', '/r:System.Core.dll')
$src = Join-Path $root 'src'

& $csc @common '/target:winexe' "/out:$out\Taskbit.exe" '/r:System.Windows.Forms.dll' '/r:System.Drawing.dll' "$src\Core.cs" "$src\App.cs"
if ($LASTEXITCODE) { throw 'Building Taskbit.exe failed.' }
& $csc @common '/target:exe' "/out:$out\taskbit-cli.exe" "$src\Core.cs" "$src\Cli.cs"
if ($LASTEXITCODE) { throw 'Building taskbit-cli.exe failed.' }

Copy-Item (Join-Path $root 'install.ps1'), (Join-Path $root 'uninstall.ps1'), (Join-Path $root 'LICENSE'), (Join-Path $root 'README.md') $out -ErrorAction SilentlyContinue
Copy-Item $icoPath $out
Copy-Item (Join-Path $root 'integrations') $out -Recurse

$zip = Join-Path $root 'dist\Taskbit-windows.zip'
Compress-Archive -Path "$out\*" -DestinationPath $zip -Force
Write-Host "Built $out"
Write-Host "Packed $zip"
