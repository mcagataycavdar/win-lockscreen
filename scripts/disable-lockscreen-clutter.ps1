#Requires -Version 5.1
<#
.SYNOPSIS
    Turns off Windows Spotlight rotation and the "fun facts, tips, tricks" text on the
    lock screen for the current user. No admin rights needed.

    Lock screen widgets / "Weather and more" are switched off in Settings; this script
    opens that page for you at the end.
#>

$ErrorActionPreference = 'Stop'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'

if (-not (Test-Path $key)) { New-Item -Path $key -Force | Out-Null }

$values = @{
    'RotatingLockScreenEnabled'         = 0  # Windows Spotlight picture rotation
    'RotatingLockScreenOverlayEnabled'  = 0  # "Get fun facts, tips, tricks and more"
    'SubscribedContent-338387Enabled'   = 0  # same tips, newer builds
}

foreach ($name in $values.Keys) {
    Set-ItemProperty -Path $key -Name $name -Value $values[$name] -Type DWord
    Write-Host "Set $name = $($values[$name])"
}

Write-Host ''
Write-Host 'One manual step left:' -ForegroundColor Yellow
Write-Host '  Settings > Personalization > Lock screen'
Write-Host '    - "Lock screen status" (or "Your widgets"): set to None / turn off'
Write-Host '    - Keep "Personalize your lock screen" on "Picture"'
Start-Process 'ms-settings:lockscreen'
