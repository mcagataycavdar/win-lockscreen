#Requires -Version 5.1
<#
.SYNOPSIS
    Removes the WinLockscreen logon task and program files.
    Your config (%USERPROFILE%\.win-lockscreen) is kept unless you pass -RemoveConfig.
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'WinLockscreen'),
    [switch]$RemoveConfig
)

$ErrorActionPreference = 'Stop'
$taskName = 'WinLockscreen'

Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
Get-Process -Name 'WinLockscreen' -ErrorAction SilentlyContinue | Stop-Process -Force

if (Test-Path $InstallDir) { Remove-Item -Recurse -Force $InstallDir }

if ($RemoveConfig) {
    $configDir = Join-Path $env:USERPROFILE '.win-lockscreen'
    if (Test-Path $configDir) { Remove-Item -Recurse -Force $configDir }
}

Write-Host 'WinLockscreen removed. Pick a new lock screen picture in Settings > Personalization > Lock screen.' -ForegroundColor Green
Start-Process 'ms-settings:lockscreen'
