<#
.SYNOPSIS
  Detects this PC, then applies only the Valorant tweaks that fit it. Fully reversible.
.DESCRIPTION
  Double-click Start.cmd for the menu, or run this script with -Action.
  It never touches Valorant's files, Vanguard, Secure Boot, TPM or drivers.
.PARAMETER Action
  Menu, Check, Apply, Undo, Fps or Test.
.PARAMETER Only
  Apply just these tweak ids, separated by commas. Run -Action Check to see the ids.
.PARAMETER Yes
  Do not ask for confirmation.
.EXAMPLE
  .\Valorant-Optimizer.ps1 -Action Check
.EXAMPLE
  .\Valorant-Optimizer.ps1 -Action Apply -Yes
.EXAMPLE
  .\Valorant-Optimizer.ps1 -Action Apply -Only cpu-idle,game-first
#>
param(
    [ValidateSet('Menu', 'Check', 'Apply', 'Undo', 'Fps', 'Test')][string]$Action = 'Menu',
    [string[]]$Only,
    [switch]$Yes,
    [switch]$Pause
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Engine.ps1')
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'tweaks.json') -Raw | ConvertFrom-Json
$Only = @($Only | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

function Start-AsAdmin([string]$Do) {
    # Opens a new window through the normal Windows "Do you want to allow..." prompt
    $list = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Action', $Do)
    if ($Only) { $list += '-Only', "`"$($Only -join ',')`"" }
    if ($Yes) { $list += '-Yes' }
    if ($Do -ne 'Menu') { $list += '-Pause' }
    try { Start-Process powershell.exe -Verb RunAs -ArgumentList $list; $true } catch { $false }
}

function Confirm-Step([string]$Question) {
    if ($Yes) { return $true }
    (Read-Host "$Question (Y/N)") -match '^\s*y'
}

function Show-Pc($Pc) {
    $kind = if ($Pc.Laptop) { 'Laptop' } else { 'Desktop' }
    Write-Host "  ${kind}:   $($Pc.Model)"
    Write-Host "  CPU:      $($Pc.Cpu)"
    Write-Host "  Graphics: $($Pc.Gpus -join ' + ')"
    Write-Host "  Memory:   $($Pc.RamGB) GB in $($Pc.RamSticks) stick(s)"
    foreach ($d in $Pc.Displays) { Write-Host "  Screen:   $($d.Size) at $($d.Hz) Hz (can do $($d.MaxHz) Hz)$(if ($d.Primary) { ', main' })" }
    Write-Host "  Valorant: $(if ($Pc.ValorantExe) { 'found' } else { 'not found' })"
}

function Show-Tweaks($Rows) {
    foreach ($r in $Rows) {
        $label, $color, $note = if ($r.Fit -eq 'skip') { 'SKIP', 'DarkGray', $r.Reason }
        elseif ($r.Ok) { 'OK', 'Green', '' }
        elseif ($r.Fit -eq 'optional') { 'OPTIONAL', 'Gray', "now $($r.Current), tweak sets $($r.Wanted); $($r.Reason)" }
        else { 'TO DO', 'Yellow', "now $($r.Current), tweak sets $($r.Wanted)" }
        Write-Host ('  {0,-9}{1,-25}{2}' -f $label, $r.Id, $r.Name) -ForegroundColor $color
        if ($note) { Write-Host ('  {0,-34}{1}' -f '', $note) -ForegroundColor DarkGray }
    }
}

function Show-Advice($Pc) {
    $tips = @()
    foreach ($d in $Pc.Displays | Where-Object { $_.MaxHz - $_.Hz -gt 1 }) {
        $tips += "A screen runs at $($d.Hz) Hz but can do $($d.MaxHz) Hz. Change it in Settings > System > Display > Advanced display."
    }
    $main = $Pc.Displays | Where-Object Primary | Select-Object -First 1
    if (-not $Pc.Laptop -and $Pc.TwoGpus -and $main -and $main.Gpu -match 'Intel.*(UHD|Iris|HD) Graphics|AMD Radeon\(TM\) Graphics') {
        $tips += 'Your main screen is plugged into the motherboard. Plug it into the graphics card.'
    }
    if ($Pc.OnBattery) { $tips += 'You are on battery. Plug in the charger: the tweaks only work when plugged in.' }
    if ($Pc.RamSticks -eq 1) { $tips += 'You have one memory stick. A matching second one usually helps FPS.' }
    if ($Pc.RamSlow) { $tips += 'Your memory runs below its rated speed. Look for XMP or EXPO in the BIOS.' }
    if ($Pc.AntivirusOn -eq $false) { $tips += 'No antivirus is on. Turn Windows Security back on: it is not worth the risk for FPS.' }
    if ($Pc.Laptop) { $tips += 'Laptops slow down when hot. Raise the back, clean the fans, and use the maker''s performance mode.' }
    $tips += 'In Valorant: Multithreaded Rendering on, Reflex On + Boost, VSync off.'
    if ($main) { $tips += "Set Max FPS to a number you can hold. The most that makes sense on your main screen is $($main.Hz - 3)." }
    foreach ($t in $tips) { Write-Host "  - $t" }
}

function Invoke-Check {
    $pc = Get-PcProfile
    Write-Host "`nThis PC" -ForegroundColor Cyan; Show-Pc $pc
    Write-Host "`nTweaks" -ForegroundColor Cyan; Show-Tweaks (Get-TweakList $config $pc)
    Write-Host "`nDo these yourself" -ForegroundColor Cyan; Show-Advice $pc
}

function Invoke-ApplyAction([string[]]$Ids) {
    $pc = Get-PcProfile
    if (-not $pc.Admin) { throw 'Applying tweaks needs administrator rights.' }
    $rows = @(Get-TweakList $config $pc)
    if ($Ids) {
        $unknown = @($Ids | Where-Object { $_ -notin $rows.Id })
        if ($unknown) { throw "Unknown tweak id: $($unknown -join ', '). Use one of: $($rows.Id -join ', ')" }
        $chosen = @($rows | Where-Object { $_.Id -in $Ids })
        foreach ($r in $chosen | Where-Object Fit -eq 'skip') { Write-Host "  Skipping $($r.Id): $($r.Reason)." -ForegroundColor DarkGray }
        $chosen = @($chosen | Where-Object Fit -ne 'skip')
    }
    else { $chosen = @($rows | Where-Object Fit -eq 'recommended') }
    if (-not $chosen) { Write-Host 'None of these tweaks fit this PC. Nothing was changed.'; return }

    Write-Host "`nThese tweaks will be active:" -ForegroundColor Cyan; Show-Tweaks $chosen
    if (Get-State) { Write-Host '  Tweaks from an earlier run that are not listed here will be put back.' -ForegroundColor DarkGray }
    if (-not (Confirm-Step "`nApply them?")) { Write-Host 'Nothing was changed.'; return }

    Invoke-Apply $chosen
    $after = @(Get-TweakList $config $pc | Where-Object { $_.Id -in $chosen.Id })
    Write-Host "`nResult" -ForegroundColor Cyan; Show-Tweaks $after
    $failed = @($after | Where-Object { -not $_.Ok })
    if ($failed) { throw "Windows did not keep: $($failed.Id -join ', '). Use Undo to go back." }
    Write-Host "`nDone and checked. Restart Windows once, then play. Undo puts everything back." -ForegroundColor Green
}

function Invoke-ChooseAction {
    $rows = @(Get-TweakList $config (Get-PcProfile) | Where-Object Fit -ne 'skip')
    Write-Host ''
    for ($i = 0; $i -lt $rows.Count; $i++) {
        $tag = if ($rows[$i].Fit -eq 'recommended') { 'recommended' } else { 'optional' }
        Write-Host ('  {0}. {1} ({2})' -f ($i + 1), $rows[$i].Name, $tag)
    }
    $picked = @([regex]::Matches((Read-Host 'Numbers to apply, for example 1,3 (empty = cancel)'), '\d+') | ForEach-Object { [int]$_.Value } | Where-Object { $_ -ge 1 -and $_ -le $rows.Count } | Select-Object -Unique)
    if (-not $picked) { Write-Host 'Nothing was changed.'; return }
    Invoke-ApplyAction @($picked | ForEach-Object { $rows[$_ - 1].Id })
}

function Invoke-UndoAction {
    if (-not (Get-State)) { Write-Host 'Nothing to undo on this PC.'; return }
    if (-not (Get-PcProfile).Admin) { throw 'Undo needs administrator rights.' }
    if (-not (Confirm-Step 'Put all original settings back?')) { Write-Host 'Nothing was changed.'; return }
    [void](Invoke-Undo)
    Write-Host 'Original settings are back. Restart Windows once.' -ForegroundColor Green
}

function Invoke-TestAction {
    $state = Get-State
    if (-not $state -or -not (Test-Plan $state.ourPlan) -or -not (Test-Plan $state.originalPlan)) {
        Write-Host 'Apply the tweaks first. This test compares your old power plan with the new one.'; return
    }
    Write-Host 'Comparing old and new power plan for about 35 seconds. Close other apps and do not use the PC.'
    $r = & (Join-Path $PSScriptRoot 'tools\Test-FramePacing.ps1') -Plan $state.originalPlan, $state.ourPlan
    $r | Select-Object @{n = 'Power plan'; e = { if ($_.Plan -eq $state.ourPlan) { 'New' } else { 'Old' } } }, AvgFps, Low1pct, RunsAvgFps, RunsLow1pct, LimitPct, TempC | Format-Table -AutoSize | Out-Host
    Write-Host 'This is not Valorant FPS. Differences under about 5% are noise.'
}

function Invoke-FpsAction {
    & (Join-Path $PSScriptRoot 'tools\Get-ValorantFps.ps1') | Format-Table -AutoSize | Out-Host
    Write-Host 'Compare the same game mode only: deathmatch always runs faster than a normal match.'
}

function Show-Menu {
    while ($true) {
        Write-Host "`n=== Valorant Optimizer $($config.version) ===" -ForegroundColor Cyan
        Write-Host '  1. Check this PC (changes nothing)'
        Write-Host '  2. Apply the recommended tweaks'
        Write-Host '  3. Choose tweaks yourself'
        Write-Host '  4. Show my real Valorant FPS'
        Write-Host '  5. Test old against new power plan'
        Write-Host '  6. Undo everything'
        Write-Host '  0. Exit'
        $choice = Read-Host 'Choose'
        if ($null -eq $choice -or $choice.Trim() -eq '0') { return }
        try {
            switch ($choice.Trim()) {
                '1' { Invoke-Check }
                '2' { Invoke-ApplyAction }
                '3' { Invoke-ChooseAction }
                '4' { Invoke-FpsAction }
                '5' { Invoke-TestAction }
                '6' { Invoke-UndoAction }
                default { Write-Host 'Type a number from 0 to 6.' }
            }
        }
        catch { Write-Host "Problem: $($_.Exception.Message)" -ForegroundColor Red }
    }
}

$code = 0
try {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin -and $Action -in 'Menu', 'Apply', 'Undo') {
        if (Start-AsAdmin $Action) { Write-Host 'Continuing in the new administrator window.'; exit 0 }
        if ($Action -ne 'Menu') { throw 'Administrator rights were declined. Nothing was changed.' }
        Write-Host 'No administrator rights: Check and FPS still work.' -ForegroundColor Yellow
    }
    if ($isAdmin -and $Action -notin 'Check', 'Fps') { Import-Version1State (Join-Path $PSScriptRoot 'backups\state.json') }
    switch ($Action) {
        'Menu' { Show-Menu }
        'Check' { Invoke-Check }
        'Apply' { Invoke-ApplyAction $Only }
        'Undo' { Invoke-UndoAction }
        'Fps' { Invoke-FpsAction }
        'Test' { Invoke-TestAction }
    }
}
catch { Write-Host "Problem: $($_.Exception.Message)" -ForegroundColor Red; $code = 1 }
if ($Pause) { [void](Read-Host 'Press Enter to close') }
exit $code
