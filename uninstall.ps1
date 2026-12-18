# Removes Taskbit. Your tasks stay in %USERPROFILE%\.taskbit unless you add -RemoveData.
#   powershell -ExecutionPolicy Bypass -File uninstall.ps1 [-RemoveData]
param([switch]$RemoveData)

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\Taskbit'

$quit = $null
if ([Threading.EventWaitHandle]::TryOpenExisting('Taskbit.App.Quit', [ref]$quit)) { [void]$quit.Set() }
for ($i = 0; $i -lt 30 -and (Get-Process Taskbit -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
Get-Process Taskbit -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Taskbit.lnk') -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Startup')) 'Taskbit.lnk') -ErrorAction SilentlyContinue

Remove-Item -Recurse -Force (Join-Path $HOME '.claude\skills\taskbit') -ErrorAction SilentlyContinue

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if ($userPath) {
    $kept = ($userPath -split ';') | Where-Object { $_ -and $_ -ne $installDir }
    [Environment]::SetEnvironmentVariable('Path', ($kept -join ';'), 'User')
}

# The script may be running from inside the install folder, so delete it after this process ends.
Start-Process cmd.exe -WindowStyle Hidden -ArgumentList '/c', "timeout /t 2 >nul & rmdir /s /q `"$installDir`""

if ($RemoveData) {
    Remove-Item -Recurse -Force (Join-Path $env:USERPROFILE '.taskbit') -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force (Join-Path $env:APPDATA 'Taskbit') -ErrorAction SilentlyContinue  # Taskbit 1.4 and earlier
    Write-Host 'Taskbit and its tasks were removed.'
} else {
    Write-Host "Taskbit was removed. Your tasks are still in $(Join-Path $env:USERPROFILE '.taskbit')."
}
