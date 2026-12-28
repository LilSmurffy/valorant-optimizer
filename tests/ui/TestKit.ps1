# What the window tests share: steps, waiting for texts, dialogs, and a check that Windows itself stays the same. Dot-source this file.
. (Join-Path $PSScriptRoot 'AppDriver.ps1')
$script:Failed = 0; $script:Steps = 0
# Settings, exports and logs of the sandbox go to a folder of this test, so that tests can run side by side and the user's own sandbox stays as it is
$script:Data = Join-Path ([IO.Path]::GetTempPath()) "RemedyOs-ui-$PID"
$env:REMEDYOS_SANDBOX_FOLDER = $script:Data
New-Item -ItemType Directory -Force $script:Data | Out-Null
# A crash that happens once in hundreds of starts can only be explained afterwards. .NET then writes the stacks of all threads to this file
$script:Dump = Join-Path ([IO.Path]::GetTempPath()) "RemedyOs-crash-$PID.dmp"
$env:DOTNET_DbgEnableMiniDump = '1'; $env:DOTNET_DbgMiniDumpType = '1'; $env:DOTNET_DbgMiniDumpName = $script:Dump

function Step([string]$Name, [scriptblock]$Do, [switch]$Always) {
    if ($script:Crashed -and -not $Always) { return }
    $script:Steps++; $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $Do; Assert-Running; "  pass  $Name ({0:0.0} s)" -f $clock.Elapsed.TotalSeconds } catch {
        if ((Test-Path $script:Dump) -and -not $script:App.HasExited) { [void]$script:App.WaitForExit(30000) }   # still writing the dump
        # Where it happened, from the inside out, such as: Expand-Element (AppDriver.ps1:73) < <ScriptBlock> (Test-App.ps1:722)
        $where = @("$($_.ScriptStackTrace)" -split "`r?`n" | Where-Object { $_ -match '^\w+ (.+?), .*[\\/]([^\\/]+\.ps1): \w+ (\d+)$' } | Select-Object -First 4 | ForEach-Object { [void]($_ -match '^\w+ (.+?), .*[\\/]([^\\/]+\.ps1): \w+ (\d+)$'); "$($Matches[1]) ($($Matches[2]):$($Matches[3]))" }) -join ' < '
        $script:Failed++; "  FAIL  $Name`n        $($_.Exception.Message)`n        At: $where`n        $(Get-Scene)"
        if ($script:App.HasExited -and -not $script:Stopped) { $script:Crashed = $true; "        RemedyOs crashed, so the other steps were skipped. Exit code 0x{0:X8}." -f $script:App.ExitCode; Get-ChildItem $script:Data -Recurse -Filter *.log | ForEach-Object { Get-Content $_.FullName -Tail 25 } | ForEach-Object { "        $_" } }
        if (Test-Path $script:Dump) { "        RemedyOs crashed. Memory dump: $script:Dump, $((Get-Item $script:Dump).Length) bytes, written $((Get-Item $script:Dump).LastWriteTime.ToString('HH:mm:ss'))" }
        if (-not $script:App.HasExited) { Get-ChildItem $script:Data -Recurse -Filter *.log | ForEach-Object { Get-Content $_.FullName -Tail 60 } | Where-Object { $_ -match 'rror|xception' } | Select-Object -Last 4 | ForEach-Object { "        Log: $_" } }
        if ((Test-Path $script:Dump) -eq $false -and $script:Shots -and -not $script:Stopped) { try { Save-Shot (Join-Path $script:Shots "Failed-$PID-$($script:Failed).png") } catch { } }
    }
}
# What the window showed when a step failed, in one line. On the PCs of GitHub nobody can look at it
function Get-Scene {
    if ($script:Stopped -or -not $script:Root) { return 'The window was closed.' }
    try {
        $size = $script:Root.Current.BoundingRectangle
        "The window was $($size.Width) x $($size.Height). Boxes: $((Get-All 'Edit' | ForEach-Object { $_.Cached.Name }) -join ', '). Texts: $((Get-Texts | Where-Object { $_ } | Select-Object -First 12) -join ' | ')"
    } catch { "The window could not be read: $($_.Exception.Message)" }
}
function Wait-Text([string]$Like, [int]$Seconds = 15) { [void](Wait-For { Get-Texts | Where-Object { $_ -like $Like } } "the text '$Like'" $Seconds) }
function Assert([bool]$Ok, [string]$Message) { if (-not $Ok) { throw $Message } }
function Shot([string]$Name) { if ($script:Shots) { Start-Sleep -Milliseconds 400; Save-Shot (Join-Path $script:Shots "$Name.png") } }
# A press while the previous dialog is still fading out is ignored, so press again, as a person would. Lists are drawn again when RemedyOS has
# read the PC again, and then the old button is gone. For a button in such a list, hand over how to find it instead of the button
function Open-Dialog($Button) {
    foreach ($try in 1..5) {
        # On a slow PC the dialog may only come up now, and the button behind it can no longer be pressed
        try { Invoke-Element $(if ($Button -is [scriptblock]) { Wait-For $Button 'the button' } else { $Button }) } catch { if (Find-Id 'Dialog') { return }; if ($try -eq 5) { throw }; Start-Sleep -Milliseconds 500; continue }
        # The dialog is there before its text and its ticks are, which shows on a slow PC. Its buttons are the last part
        foreach ($wait in 1..10) { if ($d = Find-Id 'Dialog') { foreach ($more in 1..20) { if ((Find-Id 'CloseButton' $d) -or (Find-Id 'PrimaryButton' $d)) { break }; Start-Sleep -Milliseconds 100 }; Start-Sleep -Milliseconds 200; return }; Start-Sleep -Milliseconds 100 }
    }
    throw 'The dialog did not open.'
}
function Get-DialogNumber { if ($d = Find-Id 'Dialog') { try { $d.GetRuntimeId() -join '.' } catch { 'closing' } } else { 'none' } }
# Looks inside the dialog only: "Restore" is also a button of the window, and the notice bar has a CloseButton too
function Click-Dialog([ValidateSet('PrimaryButton', 'CloseButton')][string]$Id) {
    $button = Wait-For { if ($d = Find-Id 'Dialog') { Find-Id $Id $d } } "the dialog's $Id" 6
    $this = Get-DialogNumber; Invoke-Element $button
    # The next dialog can be there before anybody saw that the first one closed
    [void](Wait-For { (Get-DialogNumber) -ne $this } 'the dialog to close' 6)
}
# Scrolls the page itself, not a list in it
function Move-Page([double]$Percent) {
    $can = [Windows.Automation.PropertyCondition]::new([Windows.Automation.ScrollPattern]::VerticallyScrollableProperty, $true)
    $page = @($script:Root.FindAll($script:Tree::Descendants, $can)) | Where-Object { $_.Current.BoundingRectangle.Width -gt 500 } | Sort-Object { -$_.Current.BoundingRectangle.Height } | Select-Object -First 1
    if ($page) { $page.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern).SetScrollPercent(-1, $Percent); Start-Sleep -Milliseconds 400 }
}
function Set-Text($Element, [string]$Text) { $Element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Text) }
function Get-Value($Element) { $Element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value }
function Get-TextOf([string]$Id) { (Wait-For { Find-Id $Id } $Id).Current.Name }
function Wait-TextOf([string]$Id, [string]$Like, [int]$Seconds = 15) { [void](Wait-For { ($e = Find-Id $Id) -and $e.Current.Name -like $Like } "'$Id' to say '$Like'" $Seconds) }
# Ticks the box that risky changes need, then approves
function Open-GameTab([string]$Name) { Select-Element (Wait-For { Find-Id "Tab$Name" } "the tab $Name"); Start-Sleep -Milliseconds 300 }
function Approve-Risk { Switch-Element (Wait-For { Find-Id 'AcceptRisk' } 'the box to accept the risk' 6); Click-Dialog 'PrimaryButton' }

function Get-State { foreach ($k in 'HKLM:\SOFTWARE\RemedyOs', 'HKCU:\Software\RemedyOs') { if (Test-Path $k) { "$k = $((Get-ItemProperty $k).State)" } else { "no $k" } }
    powercfg.exe /list; powercfg.exe /qh   # every value of the active plan, hidden ones too
    foreach ($v in ('HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl', 'Win32PrioritySeparation'), ('HKCU:\Software\Microsoft\GameBar', 'AutoGameModeEnabled'),
        ('HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR', 'HistoricalCaptureEnabled'), ('HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo', 'Enabled')) { "$($v[1]) = $((Get-ItemProperty $v[0] -ErrorAction SilentlyContinue).$($v[1]))" }
    $gpu = Get-Item 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences' -ErrorAction SilentlyContinue; if ($gpu) { $gpu.GetValueNames() | Sort-Object | ForEach-Object { "$_ = $($gpu.GetValue($_))" } }
}

function Start-Test([string]$Exe, [string]$Screenshots) {
    $script:Shots = $Screenshots
    if ($Screenshots) { New-Item -ItemType Directory -Force $Screenshots | Out-Null }
    $script:Before = (Get-State) -join "`n"
    Start-App (Resolve-Path $Exe).Path
}
function Complete-Test {
    if (-not $script:Steps) { '  FAIL  This part has no steps.'; $script:Failed++ }
    Step 'Closes by itself and leaves no process behind' { Stop-App }
    Step -Always 'Windows is exactly as it was' { $script:Stopped = $true
        $now = @(Get-State); $changed = @(Compare-Object ($script:Before -split "`n") $now | Where-Object SideIndicator -eq '=>' | ForEach-Object { "$($_.InputObject)".Trim() })
        Assert (($now -join "`n") -eq $script:Before) "Windows settings changed while the test ran, by RemedyOs or by another program: $($changed -join '; ')"
    }
    if ($script:Late) { "        Not found at once: $($script:Late -join ', ')" }
    Remove-Item $script:Data -Recurse -Force -ErrorAction SilentlyContinue
    if ($script:Failed) { "`n$($script:Failed) step(s) failed."; exit 1 }
    "`nAll steps passed."
}
