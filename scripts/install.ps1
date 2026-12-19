#Requires -Version 5.1
<#
.SYNOPSIS
    Builds WinLockscreen, copies a starter config and registers it to start at logon.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'WinLockscreen')
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$taskName = 'WinLockscreen'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '.NET 8 SDK not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0 and run this script again.'
}

# Stop a running copy so its files can be replaced.
Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
Get-Process -Name 'WinLockscreen' -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host '==> Building WinLockscreen' -ForegroundColor Cyan
dotnet publish (Join-Path $repo 'src\WinLockscreen.App\WinLockscreen.App.csproj') `
    -c Release -r win-x64 --self-contained false -o $InstallDir
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$configDir = Join-Path $env:USERPROFILE '.win-lockscreen'
$configPath = Join-Path $configDir 'config.json'
if (-not (Test-Path $configPath)) {
    New-Item -ItemType Directory -Force -Path $configDir | Out-Null
    Copy-Item (Join-Path $repo 'config\config.example.json') $configPath
    Write-Host "==> Created $configPath (edit it to match your machines)" -ForegroundColor Cyan
} else {
    Write-Host "==> Keeping existing $configPath" -ForegroundColor Cyan
}

Write-Host '==> Registering the logon task' -ForegroundColor Cyan
$exe = Join-Path $InstallDir 'WinLockscreen.exe'
$user = "$env:USERDOMAIN\$env:USERNAME"
$action = New-ScheduledTaskAction -Execute $exe -WorkingDirectory $InstallDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) `
    -MultipleInstances IgnoreNew
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger `
    -Settings $settings -Principal $principal -Force `
    -Description 'Draws homelab status on the Windows lock screen (github.com/mcagataycavdar/win-lockscreen)' | Out-Null

Start-ScheduledTask -TaskName $taskName

Write-Host ''
Write-Host 'Done. Lock your PC (Win + L) in a few seconds to see it.' -ForegroundColor Green
Write-Host "Log file: $configDir\lockscreen.log"
Write-Host 'Tip: run scripts\disable-lockscreen-clutter.ps1 to hide Windows tips and news on the lock screen.'
