<#
.SYNOPSIS
  Applies the tweaks listed in tweaks.json. Reversible with Undo.ps1.
.DESCRIPTION
  - Copies your active power plan and changes only the copy.
  - Saves every original value to backups\state.json before changing it.
  - Safe to run again after you edit tweaks.json: it updates the same plan and
    never overwrites the saved originals.
  - Never touches Valorant's files, Vanguard, Secure Boot, TPM or drivers.
.EXAMPLE
  .\Optimize.ps1
.EXAMPLE
  .\Optimize.ps1 -Check     # only show current vs wanted values
#>
param([switch]$Check)
$ErrorActionPreference = 'Stop'

$tweaks = Get-Content (Join-Path $PSScriptRoot 'tweaks.json') -Raw | ConvertFrom-Json
$stateFile = Join-Path $PSScriptRoot 'backups\state.json'
$guid = '[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}'

function Invoke-PowerCfg {
    $out = & powercfg.exe @args
    if ($LASTEXITCODE -ne 0) { throw "powercfg $args failed (exit code $LASTEXITCODE)" }
    $out
}
function Get-ActivePlan { [regex]::Match((Invoke-PowerCfg /getactivescheme), $guid).Value }
function Test-Plan($id) { [bool]($id -and ((Invoke-PowerCfg /list) -match $id)) }
function Get-PlanValue($plan, $s) {
    # The AC value is the second to last hex number, whatever the Windows language
    $hex = [regex]::Matches(((Invoke-PowerCfg /qh $plan $s.subgroup $s.setting) -join "`n"), '0x[0-9a-fA-F]{8}')
    if ($hex.Count -lt 2) { return $null }
    [Convert]::ToInt32($hex[$hex.Count - 2].Value, 16)
}
function Get-RegValue($r) {
    $item = Get-ItemProperty -Path $r.path -Name $r.key -ErrorAction SilentlyContinue
    if ($item) { $item.($r.key) } else { $null }
}
function Show-Status {
    $active = Get-ActivePlan
    foreach ($s in $tweaks.powerPlan.settings) {
        $v = Get-PlanValue $active $s
        [pscustomobject]@{ Tweak = $s.name; Current = $v; Wanted = $s.value; OK = ($v -eq $s.value) }
    }
    foreach ($r in $tweaks.registry) {
        $v = Get-RegValue $r
        [pscustomobject]@{ Tweak = $r.name; Current = $v; Wanted = $r.value; OK = ($v -eq $r.value) }
    }
}

if ($Check) { Show-Status | Format-Table -AutoSize -Wrap; return }

$me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Right-click PowerShell, choose "Run as administrator", then run this again.'
}

# 1. Save the originals once
if (Test-Path $stateFile) {
    $state = Get-Content $stateFile -Raw | ConvertFrom-Json
}
else {
    New-Item -ItemType Directory -Force (Split-Path $stateFile) | Out-Null
    $state = [pscustomobject]@{ originalPlan = (Get-ActivePlan); ourPlan = $null; registry = @() }
}
foreach ($r in $tweaks.registry) {
    if (-not ($state.registry | Where-Object { $_.path -eq $r.path -and $_.key -eq $r.key })) {
        $state.registry = @($state.registry) + [pscustomobject]@{ path = $r.path; key = $r.key; original = (Get-RegValue $r) }
    }
}

# 2. Create our power plan (a copy), or reuse it
if (-not (Test-Plan $state.ourPlan)) {
    $source = $state.originalPlan
    if (-not (Test-Plan $source)) { $source = Get-ActivePlan }
    $state.ourPlan = [regex]::Match((Invoke-PowerCfg /duplicatescheme $source), $guid).Value
}
$state | ConvertTo-Json -Depth 5 | Set-Content $stateFile -Encoding UTF8
Invoke-PowerCfg /changename $state.ourPlan $tweaks.powerPlan.name "Version $($tweaks.version)" | Out-Null

# 3. Apply (plugged-in values only; battery behavior stays as it was)
foreach ($s in $tweaks.powerPlan.settings) {
    Invoke-PowerCfg /setacvalueindex $state.ourPlan $s.subgroup $s.setting $s.value | Out-Null
}
Invoke-PowerCfg /setactive $state.ourPlan | Out-Null
foreach ($r in $tweaks.registry) {
    Set-ItemProperty -Path $r.path -Name $r.key -Value $r.value -Type DWord
}

# 4. Verify by reading everything back
$result = Show-Status
$result | Format-Table -AutoSize -Wrap
if ($result | Where-Object { -not $_.OK }) { throw 'Some tweaks did not stick, see the table above.' }
"Version $($tweaks.version) applied and verified. Restart Windows once. To revert: .\Undo.ps1"
