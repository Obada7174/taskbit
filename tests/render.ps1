# Draws the date and time pickers (English/Arabic, light/dark) into PNG files.
# Opens no window and no tray icon, and leaves a running Taskbit alone.
#   powershell -ExecutionPolicy Bypass -File tests\render.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$out = Join-Path $root 'build\render'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out 'TaskbitRender.exe'
& "$fw\csc.exe" /nologo /codepage:65001 /define:SELFTEST /target:winexe "/out:$exe" /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\src\Core.cs" "$root\src\App.cs" | Where-Object { $_ -match 'error' }
if ($LASTEXITCODE) { throw 'build failed' }
$p = Start-Process $exe -ArgumentList '--render', "`"$out`"" -PassThru -Wait
Get-ChildItem $out -Filter *.png | Select-Object -Expand Name
