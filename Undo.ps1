<#
.SYNOPSIS
  Puts back every value Optimize.ps1 changed, then removes its power plan.
#>
$ErrorActionPreference = 'Stop'
$stateFile = Join-Path $PSScriptRoot 'backups\state.json'
if (-not (Test-Path $stateFile)) { 'Nothing to undo: no backups\state.json found.'; return }

$me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Right-click PowerShell, choose "Run as administrator", then run this again.'
}
$state = Get-Content $stateFile -Raw | ConvertFrom-Json

foreach ($r in $state.registry) {
    if ($null -eq $r.original) { Remove-ItemProperty -Path $r.path -Name $r.key -ErrorAction SilentlyContinue }
    else { Set-ItemProperty -Path $r.path -Name $r.key -Value $r.original -Type DWord }
}

$plans = (& powercfg.exe /list) -join "`n"
$restore = $state.originalPlan
if ($plans -notmatch $restore) {
    Write-Warning 'Your original power plan no longer exists, switching to Balanced.'
    $restore = '381b4222-f694-41f0-9685-ff5bb260df2e'
}
& powercfg.exe /setactive $restore
if ($LASTEXITCODE -ne 0) { throw 'Could not switch back to the original power plan. Nothing was deleted.' }
if ($state.ourPlan -and $plans -match $state.ourPlan) { & powercfg.exe /delete $state.ourPlan }

Remove-Item $stateFile
'Original settings restored. Restart Windows once.'
