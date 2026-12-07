# Installs Taskbit for the current user. No admin rights needed.
#
# One line, from the internet:
#   irm https://raw.githubusercontent.com/Obada7174/taskbit/main/install.ps1 | iex
#
# From an unzipped release folder:
#   powershell -ExecutionPolicy Bypass -File install.ps1
#
# Options (environment variables, so they also work with the one-liner):
#   $env:TASKBIT_LANG = 'ar'        app language: en (default) or ar
#   $env:TASKBIT_NO_STARTUP = '1'   do not start Taskbit with Windows

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$repo = 'Obada7174/taskbit'
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\Taskbit'
$here = if ($PSScriptRoot) { $PSScriptRoot } else { '' }

Write-Host 'Installing Taskbit...' -ForegroundColor Cyan

# 1. Get the files: from this folder if it is a release folder, otherwise the latest GitHub release.
$temp = $null
if ($here -and (Test-Path (Join-Path $here 'Taskbit.exe'))) {
    $source = $here
} else {
    $temp = Join-Path ([IO.Path]::GetTempPath()) ('taskbit-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $temp | Out-Null
    $zip = Join-Path $temp 'Taskbit-windows.zip'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing "https://github.com/$repo/releases/latest/download/Taskbit-windows.zip" -OutFile $zip
    Expand-Archive $zip -DestinationPath (Join-Path $temp 'x') -Force
    $source = Join-Path $temp 'x'
}

# 2. Stop a running copy so its files can be replaced.
Get-Process Taskbit -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$installDir*" } | Stop-Process -Force
Start-Sleep -Milliseconds 300

# 3. Copy.
New-Item -ItemType Directory -Force $installDir | Out-Null
if ((Resolve-Path $source).Path -ne (Resolve-Path $installDir).Path) {
    Copy-Item (Join-Path $source '*') $installDir -Recurse -Force
}
Get-ChildItem $installDir -Recurse | Unblock-File -ErrorAction SilentlyContinue
if ($temp) { Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue }

$exe = Join-Path $installDir 'Taskbit.exe'
$cli = Join-Path $installDir 'taskbit-cli.exe'

# 4. Shortcuts: Start menu (right-click it > Pin to taskbar) and, unless turned off, Windows startup.
$shell = New-Object -ComObject WScript.Shell
function New-Shortcut($path, $arguments) {
    $s = $shell.CreateShortcut($path)
    $s.TargetPath = $exe
    $s.Arguments = $arguments
    $s.WorkingDirectory = $installDir
    $s.IconLocation = "$exe,0"
    $s.Description = 'Taskbit - tasks on your taskbar'
    $s.Save()
}
$programs = [Environment]::GetFolderPath('Programs')
New-Shortcut (Join-Path $programs 'Taskbit.lnk') ''
$startupLink = Join-Path ([Environment]::GetFolderPath('Startup')) 'Taskbit.lnk'
if ($env:TASKBIT_NO_STARTUP -eq '1') {
    Remove-Item $startupLink -ErrorAction SilentlyContinue
} else {
    New-Shortcut $startupLink '--tray'
}

# 5. Put taskbit-cli on the user PATH.
$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if (-not $userPath) { $userPath = '' }
if (($userPath -split ';') -notcontains $installDir) {
    [Environment]::SetEnvironmentVariable('Path', ($userPath.TrimEnd(';') + ';' + $installDir).TrimStart(';'), 'User')
}
if (($env:Path -split ';') -notcontains $installDir) { $env:Path += ";$installDir" }

# 6. Language, then start.
if ($env:TASKBIT_LANG -in @('ar', 'en')) { & $cli config lang $env:TASKBIT_LANG | Out-Null }
Start-Process $exe

Write-Host ''
Write-Host "Taskbit is installed in $installDir" -ForegroundColor Green
Write-Host ' - Pin it: open Start, right-click Taskbit, choose Pin to taskbar.'
Write-Host ' - Add tasks from a terminal:  taskbit-cli add "Call the bank" --date tomorrow --time 10:00'
Write-Host (' - Uninstall:  powershell -ExecutionPolicy Bypass -File "' + (Join-Path $installDir 'uninstall.ps1') + '"')
