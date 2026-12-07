# UI self-test: builds a SELFTEST copy of Taskbit that opens the time and date pop-ups, adds a task
# and ticks it off by itself, then prints the log. Uses a throwaway data folder. Your mouse is not used.
#   powershell -ExecutionPolicy Bypass -File tests\selftest.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$out = Join-Path $root 'build\selftest'
New-Item -ItemType Directory -Force $out | Out-Null
& "$fw\csc.exe" /nologo /codepage:65001 /define:SELFTEST /target:winexe "/out:$out\Taskbit.exe" /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\src\Core.cs" "$root\src\App.cs" | Where-Object { $_ -match 'error' }
if ($LASTEXITCODE) { throw 'build failed' }

$data = Join-Path $out 'data'
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory $data | Out-Null
'{"lang":"en","theme":"light"}' | Set-Content (Join-Path $data 'config.json')
$env:TASKBIT_HOME = $data

# The real app holds the single-instance lock, so pause it for the test.
$running = Get-Process Taskbit -ErrorAction SilentlyContinue
$running | Stop-Process -Force
$p = Start-Process "$out\Taskbit.exe" -PassThru -WindowStyle Minimized
if (-not $p.WaitForExit(20000)) { $p.Kill(); Write-Host 'TIMEOUT' }
Get-Content (Join-Path $data 'selftest.log') -ErrorAction SilentlyContinue
if (Test-Path (Join-Path $data 'error.log')) { Write-Host 'ERRORS:'; Get-Content (Join-Path $data 'error.log') }
Write-Host "Pictures in $data"
if ($running) { Start-Process $running[0].Path -ArgumentList '--tray' }
