<#
.SYNOPSIS
  Uses every page, button and switch of RemedyOs once and checks the result. Runs in sandbox mode only.
.DESCRIPTION
  Needs a signed-in desktop. The window appears on screen; do not click in it while the test runs.
.PARAMETER Exe
  RemedyOs.exe to test. The default is the Release build.
.PARAMETER Screenshots
  Also saves a picture of each page to this folder.
#>
param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe'),
    [string]$Screenshots
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'AppDriver.ps1')
$script:Failed = 0
if ($Screenshots) { New-Item -ItemType Directory -Force $Screenshots | Out-Null }

function Step([string]$Name, [scriptblock]$Do, [switch]$Always) {
    if ($script:Crashed -and -not $Always) { return }
    try { & $Do; Assert-Running; "  pass  $Name" } catch {
        $script:Failed++; "  FAIL  $Name`n        $($_.Exception.Message)"
        if ($script:App.HasExited -and -not $script:Stopped) { $script:Crashed = $true; "        RemedyOs crashed, so the other steps were skipped. Exit code 0x{0:X8}." -f $script:App.ExitCode }
    }
}
function Wait-Text([string]$Like, [int]$Seconds = 15) { [void](Wait-For { Get-Texts | Where-Object { $_ -like $Like } } "the text '$Like'" $Seconds) }
function Assert([bool]$Ok, [string]$Message) { if (-not $Ok) { throw $Message } }
function Shot([string]$Name) { if ($Screenshots) { Start-Sleep -Milliseconds 400; Save-Shot (Join-Path $Screenshots "$Name.png") } }
# A press while the previous dialog is still fading out is ignored, so press again, as a person would
function Open-Dialog($Button) {
    foreach ($try in 1..5) {
        Invoke-Element $Button
        foreach ($wait in 1..10) { if (Find-Id 'Dialog') { return }; Start-Sleep -Milliseconds 100 }
    }
    throw 'The dialog did not open.'
}
# Looks inside the dialog only: "Restore" is also a button of the window, and the notice bar has a CloseButton too
function Click-Dialog([ValidateSet('PrimaryButton', 'CloseButton')][string]$Id) {
    Invoke-Element (Wait-For { if ($d = Find-Id 'Dialog') { Find-Id $Id $d } } "the dialog's $Id" 6)
    [void](Wait-For { -not (Find-Id 'Dialog') } 'the dialog to close' 6)
}
function Get-State { foreach ($k in 'HKLM:\SOFTWARE\RemedyOs', 'HKCU:\Software\RemedyOs') { if (Test-Path $k) { (Get-ItemProperty $k).State } else { "no $k" } }
    powercfg.exe /list; powercfg.exe /qh   # every value of the active plan, hidden ones too
    foreach ($v in ('HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl', 'Win32PrioritySeparation'), ('HKCU:\Software\Microsoft\GameBar', 'AutoGameModeEnabled'),
        ('HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR', 'HistoricalCaptureEnabled'), ('HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo', 'Enabled')) { "$($v[1]) = $((Get-ItemProperty $v[0] -ErrorAction SilentlyContinue).$($v[1]))" }
    $gpu = Get-Item 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences' -ErrorAction SilentlyContinue; if ($gpu) { $gpu.GetValueNames() | Sort-Object | ForEach-Object { "$_ = $($gpu.GetValue($_))" } }
}

$before = (Get-State) -join "`n"
Start-App (Resolve-Path $Exe).Path
try {
    Step 'Starts in sandbox mode and says so' { Wait-Text 'Changes happen in memory only*' }
    Step 'Dashboard shows this PC and live readings' {
        $bios = Get-CimInstance Win32_ComputerSystem
        Wait-Text "*$($bios.Model)*"
        [void](Wait-For { (Get-Texts) -match '^\d+ %$' } 'a live percentage'); Shot 'Dashboard'
    }
    Step 'Dashboard buttons open their pages' {
        Invoke-Element (Find-Id 'OpenOptimize'); Wait-Text 'Safe everyday settings.*'
        Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenRecovery' } 'the button'); Wait-Text 'Saved originals'
    }
    Step 'Import of a Valorant Optimizer backup, if there is one' {
        $import = Find-Id 'ImportLegacy'
        if ($import) { Invoke-Element $import; Wait-Text 'Imported * original value*'; Assert (-not (Find-Id 'ImportLegacy')) 'Import is still offered.' }
        Shot 'Recovery'
        Assert (-not (Find-Id 'Export').Current.IsEnabled) 'Export must be off in the sandbox.'
    }
    Step 'Restore everything asks first, then restores' {
        $all = Find-Id 'RestoreAll'
        if ($all.Current.IsEnabled) {
            Open-Dialog $all; Click-Dialog 'CloseButton'; Assert (Find-Id 'RestoreAll').Current.IsEnabled 'Cancel restored something.'
            Open-Dialog (Find-Id 'RestoreAll'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored * change*'
        }
        Wait-Text 'None. RemedyOs has nothing to put back.'
    }
    Step 'Asking for a second dialog while one is open is harmless' {
        Open-Page 'Optimize'; Select-Element (Find-Id 'ProfileGaming'); Start-Sleep -Milliseconds 300
        $review = Find-Id 'Review'; Invoke-Element $review; Invoke-Element $review; [void](Wait-For { Find-Id 'Dialog' } 'the dialog'); Invoke-Element $review; Start-Sleep -Milliseconds 500
        Click-Dialog 'CloseButton'
        # As fast as possible, at every moment of opening and closing
        foreach ($i in 1..25) { Invoke-Element $review; if ($d = Find-Id 'Dialog') { if ($c = Find-Id 'CloseButton' $d) { Invoke-Element $c } } }
        Start-Sleep -Milliseconds 600; if (Find-Id 'Dialog') { Click-Dialog 'CloseButton' }
        Assert (-not (Find-Name 'Something went wrong')) 'An error was shown.'
    }
    Step 'Each profile can be chosen' {
        Open-Page 'Optimize'
        foreach ($p in @{ Gaming = 'Balanced, plus*' }, @{ Aggressive = 'Gaming, plus*' }, @{ Custom = 'Your own selection.' }, @{ Balanced = 'Safe everyday*' }, @{ Gaming = 'Balanced, plus*' }) {
            Select-Element (Find-Id "Profile$($p.Keys)"); Wait-Text "$($p.Values)"
        }
    }
    Step 'Review shows before and after, and Cancel changes nothing' {
        $review = Find-Id 'Review'; Assert $review.Current.IsEnabled 'Nothing to review: this PC already has every Gaming setting.'
        Open-Dialog $review; Wait-Text 'Highest risk: *'; Assert ([bool]((Get-Texts) -match [char]0x2192)) 'No before and after values.'
        Shot 'Review'; Click-Dialog 'CloseButton'; Assert (-not (Find-Name 'Applied by RemedyOs')) 'Cancel applied something.'
    }
    Step 'Apply, then the page shows it as applied' {
        Open-Dialog (Find-Id 'Review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Applied * change*'; Wait-Text 'Applied by RemedyOs'
        Assert (-not (Find-Id 'Review').Current.IsEnabled) 'There is still something to apply.'
    }
    Step 'One tweak can be restored by itself' {
        Expand-Element (Find-Name 'Let the CPU rest*' 'Button'); Expand-Element (Find-Name 'Turn off power saving*' 'Button')
        Start-Sleep -Milliseconds 700; Shot 'Optimize'
        $applied = @(Get-Texts | Where-Object { $_ -eq 'Applied by RemedyOs' }).Count
        Open-Dialog (Wait-For { Find-Name 'Restore Turn off*' 'Button' } 'a Restore button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
        Assert (@(Get-Texts | Where-Object { $_ -eq 'Applied by RemedyOs' }).Count -eq $applied - 1) 'The wrong number of tweaks was restored.'
    }
    Step 'Changing a checkbox switches to Custom' {
        Select-Element (Find-Id 'ProfileGaming'); Start-Sleep -Milliseconds 300
        Switch-Element (Wait-For { Find-Name 'Select *' 'CheckBox' } 'a checkbox'); Wait-Text 'Your own selection.'
    }
    Step 'Search finds a tweak and opens it' {
        Open-Page 'Settings'
        (Find-Name 'Search pages and tweaks' 'Edit').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('game mode')
        Invoke-Element (Find-Id 'Search'); Wait-Text 'Turns on Windows Game Mode*'
    }
    Step 'Games page lists games or says there are none' {
        Open-Page 'Games'; Wait-Text 'Your real VALORANT FPS'
        [void](Wait-For { (Get-Texts) -match '^(No finished rounds|Slowest round)' } 'the FPS table or its empty message')
    }
    Step 'Benchmark can be stopped' {
        Open-Page 'Benchmark'; Invoke-Element (Find-Id 'BenchRun'); Invoke-Element (Wait-For { Find-Id 'BenchStop' } 'the Stop button'); Wait-Text 'Cancelled'
    }
    Step 'Benchmark runs and shows a result' {
        [void](Wait-For { (Find-Id 'BenchRun').Current.IsEnabled } 'the Run button'); Invoke-Element (Find-Id 'BenchRun'); Wait-Text 'Run it again after a change*' 25; Shot 'Benchmark'
        # The sandbox only pretends to switch plans, so the result must name the plan that was really measured
        $real = (powercfg.exe /getactivescheme) -replace '^.*?\((.*)\).*$', '$1'; Wait-Text "Power plan: $real"
        Assert (-not (Find-Name 'Cancelled')) 'The old notice is still there.'
        Assert (-not (Find-Id 'BenchCompare').Current.IsEnabled) 'Compare must be off in the sandbox.'
    }
    Step 'Themes, refresh time and log switch work' {
        Open-Page 'Settings'
        foreach ($name in 'Light', 'Dark', 'Same as Windows') {
            $theme = Find-Id 'Theme'; Expand-Element $theme; Select-Element (Wait-For { Find-Name $name 'ListItem' } $name); Start-Sleep -Milliseconds 500; Shot "Settings-$($name -replace ' ')"
            if ($name -eq 'Light') { Open-Page 'Dashboard'; Start-Sleep 1; Shot 'Dashboard-Light'; Open-Page 'Settings' }
        }
        $refresh = Find-Id 'Refresh'; $value = $refresh.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern)
        $value.SetValue(5); Assert ($value.Current.Value -eq 5) 'The refresh time was not kept.'; $value.SetValue(2)
        Switch-Element (Find-Id 'Logging'); Switch-Element (Find-Id 'Logging')
    }
    Step 'Menu button closes and opens the menu' {
        $toggle = Get-All | Where-Object { $_.Current.AutomationId -like '*PaneToggle*' } | Select-Object -First 1; Assert ([bool]$toggle) 'No menu button.'
        Invoke-Element $toggle; Start-Sleep -Milliseconds 400; Invoke-Element $toggle
    }
}
finally { Step 'Closes by itself and leaves no process behind' { Stop-App } }
Step -Always 'Windows is exactly as it was' { $script:Stopped = $true; 
    $now = @(Get-State); $changed = @(Compare-Object ($before -split "`n") $now | Where-Object SideIndicator -eq '=>' | ForEach-Object { "$($_.InputObject)".Trim() })
    Assert (($now -join "`n") -eq $before) "Windows settings changed while the test ran, by RemedyOs or by another program: $($changed -join '; ')"
}
if ($script:Failed) { "`n$($script:Failed) step(s) failed."; exit 1 }
"`nAll steps passed."
