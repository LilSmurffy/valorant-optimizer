<#
.SYNOPSIS
  Uses the pages of RemedyOs like a person would, and checks the result. Runs in sandbox mode only. Run-Tests.ps1 runs all parts.
.DESCRIPTION
  Needs a signed-in desktop. Buttons that open a part of Windows, such as Settings or Task Manager, are only looked for and not pressed.
.PARAMETER Part
  The parts do not depend on each other and can run at the same time.
.PARAMETER Exe
  RemedyOs.exe to test. The default is the Release build.
.PARAMETER Screenshots
  Also saves pictures of the pages to this folder.
.PARAMETER Theme
  The theme to start with.
#>
param(
    [Parameter(Mandatory)][ValidateSet('EnduranceKeys', 'Pages1', 'Pages2', 'Pages3', 'Basics', 'Home', 'Optimize', 'Benchmark', 'Hardware', 'Sound', 'Displays', 'Devices', 'Tools', 'Network', 'Services', 'Startup', 'Apps', 'AppCenter', 'AppLists', 'AppCollections', 'AppMissing', 'AppClosing', 'Registry', 'Recovery', 'Repair', 'Games', 'Library', 'Covers', 'SessionChoice', 'Measured', 'Files', 'Options', 'FirstPage1', 'FirstPage2', 'FirstPage3', 'Reach1', 'Reach2', 'Reach3', 'Tweaks', 'Detector', 'Lab', 'Diagnostics', 'Profiles', 'Overview', 'Palette', 'RegistrySearch', 'Power', 'PowerCompare', 'Endurance', 'Endurance2', 'Scale', 'Scale2', 'Cleanup', 'CleanupFiles', 'CleanupCut', 'Telemetry', 'Drivers', 'Updates', 'Look', 'Keys', 'Mouse', 'AllBenchmarks')][string]$Part,
    [string]$Exe = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe'),
    [string]$Screenshots,
    [ValidateSet('Dark', 'Light', 'System')][string]$Theme = 'Dark'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestKit.ps1')
. (Join-Path $PSScriptRoot 'ListKit.ps1')
. (Join-Path $PSScriptRoot 'HandleKinds.ps1')

# A "game" of our own: a program that does nothing for a few seconds. And a folder with files of a known size
$gameName = "RemedyOsTestGame$PID"; $game = Join-Path $script:Data "$gameName.exe"
Add-Type -OutputAssembly $game -OutputType ConsoleApplication -TypeDefinition 'class Game { static void Main() { System.Threading.Thread.Sleep(5000); } }'
$files = Join-Path $script:Data 'Measure'; New-Item -ItemType Directory -Force "$files\Big" | Out-Null
[IO.File]::WriteAllBytes("$files\Big\a.bin", [byte[]]::new(3MB)); [IO.File]::WriteAllBytes("$files\small.bin", [byte[]]::new(1MB))
# Without sounds, because somebody may be working or playing on this PC meanwhile
@{ Theme = $Theme; Sounds = $false; AdvancedMode = ($Part -like 'Pages*' -or $Part -like 'Endurance*' -or $Part -like 'Scale*' -or $Part -eq 'Files'); Games = @(@{ Id = 'added-0123456789'; Name = $gameName; Executable = $game }) } | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $script:Data 'settings.json')

# A PC whose record of originals is damaged, with the copy from before the last change next to it. Only in the memory of the sandbox
if ($Part -eq 'Repair') {
    $entry = @{ Path = 'HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl'; ValueName = 'Win32PrioritySeparation'; Existed = $true; Kind = 'DWord'; Data = '2'; TweakId = 'game-first'; Captured = '2026-01-01T00:00:00+00:00'; Source = 'RemedyOS' }
    $good = @{ Schema = 1; Baseline = @($entry) } | ConvertTo-Json -Depth 5 -Compress
    $keys = 'HKEY_LOCAL_MACHINE\SOFTWARE\RemedyOs', 'HKEY_CURRENT_USER\Software\RemedyOs'
    @('Windows Registry Editor Version 5.00', '', "[$($keys[0])]", '"State"="{ damaged"', ('"State.previous"="{0}"' -f $good.Replace('\', '\\').Replace('"', '\"')),
        '', "[$($keys[1])]", '"State"=-', '"State.previous"=-', '', '[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\PriorityControl]', '"Win32PrioritySeparation"=dword:00000026') | Set-Content (Join-Path $script:Data 'sandbox.reg')
    $other = @{ Path = 'HKCU\Software\Microsoft\GameBar'; ValueName = 'AutoGameModeEnabled'; Existed = $true; Kind = 'DWord'; Data = '77'; TweakId = 'game-mode'; Captured = '2026-01-01T00:00:00+00:00'; Source = 'RemedyOS' }
    $recovery = Join-Path $script:Data 'my-recovery.json'; @{ Machine = @{ Schema = 1 }; User = @{ Schema = 1; Baseline = @($other) } } | ConvertTo-Json -Depth 6 | Set-Content $recovery
}

# A PC that was switched off in the middle of a session: its setting is still on, and the session is still open
if ($Part -eq 'Library') {
    $entry = @{ Path = 'HKCU\Software\Microsoft\GameBar'; ValueName = 'AutoGameModeEnabled'; Existed = $true; Kind = 'DWord'; Data = '0'; TweakId = 'game-mode'; Captured = '2026-01-01T00:00:00+00:00'; Source = 'RemedyOS' }
    $state = @{ Schema = 1; Baseline = @($entry); Applied = @(@{ Id = 'game-mode'; State = 'Applied'; Changed = '2026-01-01T00:00:00+00:00' }); Session = @{ GameId = 'added-0123456789'; GameName = $gameName; TweakIds = @('game-mode'); Started = '2026-01-01T00:00:00+00:00' } } | ConvertTo-Json -Depth 5 -Compress
    @('Windows Registry Editor Version 5.00', '', '[HKEY_CURRENT_USER\Software\RemedyOs]', ('"State"="{0}"' -f $state.Replace('\', '\\').Replace('"', '\"')), '', '[HKEY_CURRENT_USER\Software\Microsoft\GameBar]', '"AutoGameModeEnabled"=dword:00000001') | Set-Content (Join-Path $script:Data 'sandbox.reg')
}
# A PC without Windows Package Manager
if ($Part -eq 'AppMissing') { $env:REMEDYOS_SANDBOX_PACKAGES = 'missing' }
# A PC on which RemedyOS never changed anything, and Game Mode is off
if ($Part -eq 'Home') {
    @('Windows Registry Editor Version 5.00', '', '[HKEY_LOCAL_MACHINE\SOFTWARE\RemedyOs]', '"State"=-', '"State.previous"=-', '', '[HKEY_CURRENT_USER\Software\RemedyOs]', '"State"=-', '"State.previous"=-', '',
        '[HKEY_CURRENT_USER\Software\Microsoft\GameBar]', '"AutoGameModeEnabled"=dword:00000000') | Set-Content (Join-Path $script:Data 'sandbox.reg')
}
# A PC on which Game Mode was switched off, so that a session has something to switch on
if ($Part -eq 'SessionChoice') { @('Windows Registry Editor Version 5.00', '', '[HKEY_CURRENT_USER\Software\Microsoft\GameBar]', '"AutoGameModeEnabled"=dword:00000000') | Set-Content (Join-Path $script:Data 'sandbox.reg') }

# A PC on which RemedyOS never changed anything, and Windows shows its usual tips. With an interrupted batch, one of two changes was made
if ($Part -like 'Cleanup*' -or $Part -like 'Reach*' -or $Part -in 'Telemetry', 'Look', 'Keys', 'Mouse') {
    $made = [int]($Part -ne 'CleanupCut'); $explorer = 'HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion'
    @('Windows Registry Editor Version 5.00', '', '[HKEY_LOCAL_MACHINE\SOFTWARE\RemedyOs]', '"State"=-', '"State.previous"=-', '', '[HKEY_CURRENT_USER\Software\RemedyOs]', '"State"=-', '"State.previous"=-', '',
        "[$explorer\ContentDeliveryManager]", "`"RotatingLockScreenOverlayEnabled`"=dword:0000000$made", "`"SubscribedContent-338387Enabled`"=dword:0000000$made", '', "[$explorer\Explorer\Advanced]", '"ShowSyncProviderNotifications"=dword:00000001', '',
        "[$explorer\AdvertisingInfo]", '"Enabled"=dword:00000001', '', "[$explorer\Privacy]", '"TailoredExperiencesWithDiagnosticDataEnabled"=dword:00000001') | Set-Content (Join-Path $script:Data 'sandbox.reg')
}
if ($Part -eq 'CleanupCut') {
    $cut = foreach ($s in @('no-lock-screen-tips', 'No tips on the lock screen', 'Started'), @('no-explorer-ads', 'No messages from OneDrive in File Explorer', 'Planned')) { @{ Step = @{ Key = "setting.$($s[0])"; Label = $s[1]; Scope = 'User'; Tweak = $s[0] }; State = $s[2]; Result = $null } }
    @{ Schema = 1; Group = 'interrupted'; Started = '2026-12-01T10:00:00+00:00'; Steps = @($cut) } | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $script:Data 'cleanup-journal.json')
}
# A made-up release of RemedyOS. The checksum is right, and the file is no program
if ($Part -eq 'Updates') {
    $size = 3MB; $assets = foreach ($a in 'x64', 'arm64') { $file = Join-Path $script:Data "RemedyOs-99.0.0-win-$a-portable.zip"; $bytes = [byte[]]::new($size); [Random]::new(5).NextBytes($bytes); [IO.File]::WriteAllBytes($file, $bytes)
        @{ name = Split-Path $file -Leaf; state = 'uploaded'; size = $size; digest = "sha256:$((Get-FileHash $file).Hash.ToLower())" } }
    ConvertTo-Json @(@{ tag_name = 'v99.0.0'; body = "**A made-up version** for this test`n- One line"; assets = @($assets) }) -Depth 5 | Set-Content (Join-Path $script:Data 'sandbox-releases.json')
}
# Two graphics chips and two offers that are made up. The page says so
if ($Part -eq 'Drivers') { Copy-Item (Join-Path $PSScriptRoot 'sandbox-drivers.json') $script:Data }

# A PC that somebody "tuned" with advice from old forums
if ($Part -eq 'Detector') {
    @('Windows Registry Editor Version 5.00', '', '[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile]', '"SystemResponsiveness"=dword:00000000', '',
        '[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters]', '"TcpWindowSize"=dword:0000faf0', '"Tcp1323Opts"=dword:00000001', '', '[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\GraphicsDrivers]', '"TdrLevel"=dword:00000000') | Set-Content (Join-Path $script:Data 'sandbox.reg')
}

# Invented snapshots, only for the folder of this test: one value better, one worse, two that only differ by chance
if ($Part -eq 'Lab') {
    $n = 0
    $snapshots = foreach ($s in @('First', 'Balanced', 100, 80, 60), @('Middle', 'Balanced', 100, 80, 60), @('Third', 'Tuned', 120, 80.5, 80)) {
        $n++; $values = foreach ($v in @('Frame pacing', 'pacing', 'Average', 'frames/s', $true, ($s[2])), @('Frame pacing', 'pacing-low', '1% low', 'frames/s', $true, ($s[3])), @('Start of a program', 'start', 'From click to finish', 'ms', $false, ($s[4])), @('Processor', 'cpu-all', 'All threads', 'blocks/s', $true, 1000)) {
            @{ Test = $v[0]; Id = $v[1]; Name = $v[2]; Unit = $v[3]; HigherIsBetter = $v[4]; Values = @(($v[5] * 0.99), $v[5], ($v[5] * 1.01)) } }
        @{ Id = "aaaaaaaaaaa$n"; Name = $s[0]; Time = "2026-12-2${n}T10:00:00+00:00"; Rounds = 3; Values = @($values); Conditions = @{ Processor = 'Invented'; Graphics = @('Invented'); MemoryGb = 16; Windows = 'Windows 11'; PowerPlan = $s[1]; OnBattery = $false; App = 'test'; BusyBefore = 3 } }
    }
    ConvertTo-Json @($snapshots) -Depth 6 | Set-Content (Join-Path $script:Data 'snapshots.json')
}

# Invented measurements, only for the folder of this test
if ($Part -eq 'Measured') {
    $random = [Random]::new(7)
    $runs = foreach ($n in 0..5) {
        $fps = 118 + 6 * $n; $ms = 1000 / $fps
        $fpsSeries = @(1..300 | ForEach-Object { [Math]::Round($fps + 12 * [Math]::Sin($_ / 25) + $random.NextDouble() * 6 - 3, 1) }); $series = @($fpsSeries | ForEach-Object { [Math]::Round(1000 / $_ * (1.15 + $random.NextDouble() * 0.5), 2) }); foreach ($k in 40, 41, 170) { $series[$k] = 48 - 4 * $n }
        @{ Time = "2026-12-$(10 + $n)T20:15:00+00:00"; GameId = 'added-0123456789'; Game = $gameName; PowerPlan = 'Balanced'; OnBattery = $false; Session = "$(if ($n -gt 2) { 'Turn on Game Mode' })"
            Usage = @{ CpuAverage = 41; CpuHighest = 83; Gpu = 'Invented graphics card'; GpuAverage = 96 - $n; GpuHighest = 100; RamHighest = 11GB; VideoMemoryHighest = 5GB; TemperatureHighest = 74 }
            Frames = @{ Source = 'DirectX 10 to 12'; Seconds = 180; Frames = 180 * $fps; AverageFps = $fps; OnePercentLow = 0.68 * $fps; PointOnePercentLow = 0.45 * $fps; MedianMs = $ms; SlowestMs = 48; EvenPercent = 98.2; Series = $series; NinetyFivePercentMs = 1.3 * $ms; NinetyNinePercentMs = 1.47 * $ms; FpsSeries = $fpsSeries; Stutters = @(24, 102) } }
    }
    ConvertTo-Json @($runs) -Depth 6 -Compress | Set-Content (Join-Path $script:Data 'games.json')
}
# What screen readers and the keyboard need: a name, and a way to get there without a mouse
function Find-Unreachable {
    $request = [Windows.Automation.CacheRequest]::new(); foreach ($p in $script:Ae::NameProperty, $script:Ae::ControlTypeProperty, $script:Ae::AutomationIdProperty, $script:Ae::IsEnabledProperty, $script:Ae::IsKeyboardFocusableProperty, $script:Ae::IsOffscreenProperty, $script:Ae::ClassNameProperty) { $request.Add($p) }
    $types = foreach ($t in 'Button', 'CheckBox', 'RadioButton', 'ComboBox', 'Edit', 'Slider', 'Hyperlink') { [Windows.Automation.PropertyCondition]::new($script:Ae::ControlTypeProperty, [Windows.Automation.ControlType]::$t) }
    $active = $request.Activate(); try { $found = $script:Root.FindAll($script:Tree::Descendants, [Windows.Automation.OrCondition]::new($types)) } finally { $active.Dispose() }
    foreach ($e in $found) { $c = $e.Cached
        if (-not $c.IsEnabled -or $c.IsOffscreen -or $c.AutomationId -match 'SmallDecrease|SmallIncrease|LargeDecrease|LargeIncrease|^(Minimize|Maximize|Close|Restore)$' -or $c.ClassName -eq 'RepeatButton') { continue }
        $what = "$($c.ControlType.ProgrammaticName -replace 'ControlType.') '$($c.Name)' $($c.AutomationId)"
        if (-not $c.Name.Trim()) { "$what has no name" } elseif (-not $c.IsKeyboardFocusable) { "$what cannot be reached with the keyboard" } }
}
# The rules of the cleanup are for Windows on personal PCs. On a server, such as some PCs of GitHub, the app has to say so and suggest nothing
$isServer = (Get-CimInstance Win32_OperatingSystem).ProductType -ne 1; $scanned = if ($isServer) { 'RemedyOS has no suggestions for this Windows' } else { '* suggestion* for this PC' }
# On a PC where an original is really gone, such as a deleted power plan, RemedyOS has to say so, and everything else still goes back. Returns a note then
function Restore-All {
    $gone = @(Get-Texts | Where-Object { $_ -like '* cannot go back' }).Count
    Open-Dialog (Get-Id 'RestoreAll'); Click-Dialog 'PrimaryButton'; Wait-Text $(if ($gone) { "$gone of * failed" } else { 'Restored * change*' })
    if ($gone) { "        $gone original(s) of this PC are gone, and RemedyOS said so." }
}
function Get-Setting([string]$Name) { (Get-Content (Join-Path $script:Data 'settings.json') -Raw | ConvertFrom-Json).$Name }

Start-Test $Exe $Screenshots
try {
    if ($Part -like 'Pages*') {
    Step 'Every third page opens, shows its title, reports no error, and everything on it has a name and can be reached with the keyboard' {
        [void](Wait-For { Find-Id 'NextStep' } 'Home')
        $pages = @(Get-PageIds | ForEach-Object { [pscustomobject]@{ Id = $_ } })
        Assert ($pages.Count -ge 30) "There are only $($pages.Count) pages."
        $unreachable = @()
        for ($i = [int]$Part.Substring(5) - 1; $i -lt $pages.Count; $i += 3) {
            $page = $pages[$i]; Open-Page $page.Id; $entry = (Get-Id "Nav$($page.Id)").Current; Assert ((Get-Id "Nav$($page.Id)").GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) "$($page.Id) is not marked as open."
            if ($page.Id -ne 'Dashboard') { Wait-Text $entry.Name }
            [void](Wait-For { -not (Find-Name 'Reading' 'ProgressBar') } "$($entry.Name) to finish reading" 40); Start-Sleep -Milliseconds 900
            Assert (-not (Find-Name 'Something went wrong')) "$($entry.Name) shows an error."; Shot "Page-$($page.Id)"; $unreachable += @(Find-Unreachable | ForEach-Object { "$($page.Id): $_" })
        }
        Assert (-not $unreachable) "For screen readers and the keyboard: $($unreachable -join '; ')"
    }
    }
    if ($Part -eq 'Basics') {
    Step 'Starts in sandbox mode and says so' { Wait-Text 'Changes happen in memory only*' }
    Step 'PC details shows this PC and live readings' {
        $bios = Get-CimInstance Win32_ComputerSystem
        Open-Page 'PcDetails'; Wait-Text "*$($bios.Model)*"
        [void](Wait-For { (Get-Texts) -match '^\d+ %$' } 'a live percentage'); Shot 'PcDetails'
    }
    Step 'The shortcuts of the start page open their pages' {
        Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenAppCenter' } 'the button'); [void](Wait-For { Find-Id 'AppSearch' } 'the App Center')
        Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenCleanup' } 'the button'); [void](Wait-For { Find-Id 'PresetBalanced' } 'the goals to choose from' 60)
        Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenDrivers' } 'the button'); [void](Wait-For { Find-Id 'CheckDrivers' } 'the drivers')
        Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenHistory' } 'Undo changes'); Wait-Text 'Recent changes'; Open-Page 'Recovery'; Wait-Text 'Saved originals'
    }
    Step 'Import of a Valorant Optimizer backup, if there is one' {
        $import = Find-Id 'ImportLegacy'
        if ($import) { Invoke-Element $import; Wait-Text 'Imported * original value*'; Assert (-not (Find-Id 'ImportLegacy')) 'Import is still offered.' }
        Shot 'Recovery'
        Assert (-not (Get-Id 'Export').Current.IsEnabled) 'Export must be off in the sandbox.'
    }
    Step 'Restore everything asks first, then restores' {
        $all = Get-Id 'RestoreAll'
        if ($all.Current.IsEnabled) {
            Open-Dialog $all; Click-Dialog 'CloseButton'; Assert (Get-Id 'RestoreAll').Current.IsEnabled 'Cancel restored something.'
            if (Restore-All) { return }
        }
        Wait-Text 'None. RemedyOS has nothing to put back.'
    }
    Step 'Statistics show real VALORANT FPS, say when there is none yet, and nothing without the game' {
        # The logs come from this test, so the result does not depend on what is installed or was played on this PC
        Open-Page 'Games'; Wait-Text $gameName; Start-Sleep -Milliseconds 1500; $texts = Get-Texts
        Open-Page 'Benchmark'; Open-GameTab 'Statistics'; if ($texts -contains 'VALORANT') { Wait-Text 'Your real VALORANT FPS'; Wait-Text 'No finished rounds were found*'; '        VALORANT is on this PC.' }
        else { Assert (-not (Find-Name 'Your real VALORANT FPS')) 'It speaks of a game that is not here.'; '        VALORANT is not on this PC.' }
        Assert (-not (Find-Name 'Slowest round')) 'It shows rounds that are not from this test.'
        $logs = New-Item -ItemType Directory -Force (Join-Path $script:Data 'VALORANT'); Copy-Item (Join-Path $PSScriptRoot '..\RemedyOs.Tests\Fixtures\ShooterGame.log') $logs
        Open-Page 'Settings'; Open-Page 'Benchmark'; Open-GameTab 'Statistics'; Wait-Text 'Slowest round'; Wait-Text '400'; $texts = Get-Texts   # 1000 frames at 4 ms and 3000 at 2 ms
        Assert ($texts -contains 'Your real VALORANT FPS' -and -not ($texts -like 'No finished rounds*')) 'The table and the message do not fit together.'
    }
    Step 'Menu button closes and opens the menu' {
        $toggle = Get-All 'Button' | Where-Object { $_.Cached.AutomationId -like '*PaneToggle*' } | Select-Object -First 1; Assert ([bool]$toggle) 'No menu button.'
        Invoke-Element $toggle; Start-Sleep -Milliseconds 400; Invoke-Element $toggle
    }
    }
    if ($Part -eq 'Home') {
    Step 'Home offers one next step, and says that nothing was changed yet' {
        Wait-TextOf 'NextTitle' 'What would you like to improve?'; Assert ((Get-Id 'NextStep').Current.Name -eq 'Scan my PC') "The button says $((Get-Id 'NextStep').Current.Name)."
        Wait-TextOf 'Assurance' 'This checks your PC locally. Nothing changes until you approve it.'; Wait-Text 'RemedyOS has not changed anything yet.*'; Shot 'Home'
        Assert (-not ((Get-Texts) -match '^\d+ %$|score')) 'Home shows readings or a score.'
    }
    Step 'PC details says what is in this PC' {
        Open-Page 'PcDetails'; $cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim(); Wait-Text "$cpu*"
        foreach ($gpu in Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -like 'PCI*' }) { Wait-Text $gpu.Name }; Shot 'Home-Pc'
    }
    Step 'Home shows what was selected and not applied, and leads to it' {
        Open-Page 'Tweaks'; Set-Text (Wait-For { Find-Id 'TweakSearch' } 'the search box') 'Turn on Game Mode'; Switch-Element (Wait-For { Find-Name 'Select Turn on Game Mode' 'CheckBox' } 'the tweak')
        Open-Page 'Dashboard'; $line = Wait-For { Find-Id 'PendingTweaks' } 'the line'; Assert ($line.Current.Name -like '1 setting selected on Tweak Explorer*') "It says: $($line.Current.Name)"; Shot 'Home-Pending'
        Invoke-Element $line; [void](Wait-For { if (Test-Button 'Review') { Find-Id 'Review' } } 'the button to review')
    }
    Step 'The last change can be undone and done again from Home' {
        Open-Dialog (Get-Id 'Review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Applied 1 change'
        Open-Page 'Dashboard'; $undo = Wait-For { Find-Name 'Undo: Applied: Turn on Game Mode*' 'Button' } 'Undo'; Wait-TextOf 'RecentTitle' 'Applied: Turn on Game Mode*'; Shot 'Home-Changed'
        Open-Dialog $undo; [void](Wait-For { Find-Name 'Undo 1 change[?]' } 'the question'); Shot 'Home-Undo'; Click-Dialog 'CloseButton'; Assert ([bool](Find-Name 'Undo: Applied: *' 'Button')) 'Cancel undid something.'
        Open-Dialog (Get-Named 'Undo: Applied: *' 'Button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Undone 1 change'
        $again = Wait-For { Find-Name 'Do again: Restored: Turn on Game Mode*' 'Button' } 'Do again'; Assert (-not (Find-Name 'Undo: *' 'Button')) 'What was undone can still be undone.'; Shot 'Home-Undone'
        Open-Dialog $again; Click-Dialog 'PrimaryButton'; Wait-Text 'Applied 1 change'; [void](Wait-For { Find-Name 'Undo: Applied: Turn on Game Mode*' 'Button' } 'Undo')
        Assert (-not (Find-Name 'Do again: *' 'Button')) 'It is in use and still offered.'
        Open-Page 'History'; Open-Dialog (Wait-For { Find-Name 'Undo: Applied: *' 'Button' } 'Undo in the history'); Click-Dialog 'PrimaryButton'; Wait-Text 'Undone 1 change'; Shot 'History-Undone'
    }
    Step 'The menu has six destinations, and the tools for experts open below them' {
        foreach ($id in 'GoHome', 'GoOptimize', 'GoApps', 'GoGaming', 'GoDrivers', 'GoUndo', 'GroupExpert') { [void](Get-Id $id) }; Open-Page 'Dashboard'
        # A new program starts with the tools closed. The steps before opened them
        Collapse-Element (Get-Id 'GroupExpert'); [void](Wait-For { -not (Find-Id 'NavServices') } 'the tools to close'); Shot 'Menu-Closed'
        Expand-Element (Get-Id 'GroupExpert'); [void](Wait-For { Find-Id 'NavServices' } 'the tools to open')
    }
    Step 'A page is still found by the name it had before' {
        Invoke-Element (Get-Id 'OpenPalette'); Set-Text (Wait-For { Find-Id 'PaletteBox' } 'the box to type in') 'smart optimize'; Invoke-Element (Wait-For { Find-Name 'Smart Optimize, Everyday settings' 'ListItem' } 'the page'); [void](Wait-For { Find-Id 'GoalEveryday' } 'Everyday settings')
    }
    Step 'Back returns to the page before, where it was left' {
        function Step-Back { Invoke-Element (Wait-For { Get-All 'Button' | Where-Object { $_.Cached.AutomationId -like '*Back*' -and $_.Cached.IsEnabled } | Select-Object -First 1 } 'Back') }
        Open-Page 'Health'; Wait-TextOf 'HealthSummary' '*Looked at *' 40   # by way of Home, which opens with its first page
        Step-Back; [void](Wait-For { Find-Id 'NextStep' } 'Home'); Step-Back; [void](Wait-For { Find-Id 'GoalEveryday' } 'the page before Home')
    }
    }
    if ($Part -eq 'Optimize') {
    # What a PC has already is folded, and the list is built again after every change
    function Show-Configured { if (-not (Find-Name 'Applied by RemedyOS' 'Text')) { Invoke-Element (Wait-For { Find-Id 'Configured' } 'what is configured already'); Wait-Text 'Applied by RemedyOS' } }
    Step 'This PC as it was before Valorant Optimizer, so that there is something to change' {
        Open-Page 'Recovery'; Wait-Text 'Saved originals'
        if ($import = Find-Id 'ImportLegacy') { Invoke-Element $import; Wait-Text 'Imported * original value*' }
        if ((Get-Id 'RestoreAll').Current.IsEnabled) { Restore-All }
    }
    Step 'Asking for a second dialog while one is open is harmless' {
        Open-Page 'Optimize'; Select-Element (Get-Id 'GoalGaming'); Start-Sleep -Milliseconds 300
        $review = Get-Id 'Review'; Invoke-Element $review; Invoke-Element $review; [void](Wait-For { Find-Id 'Dialog' } 'the dialog'); Invoke-Element $review; Start-Sleep -Milliseconds 500
        Click-Dialog 'CloseButton'
        # As fast as possible for a while, to hit every moment of opening and closing
        $until = (Get-Date).AddSeconds(5)
        while ((Get-Date) -lt $until) { Invoke-Element $review; if ($d = Find-Id 'Dialog') { if ($c = Find-Id 'CloseButton' $d) { Invoke-Element $c } } }
        Start-Sleep -Milliseconds 600; if (Find-Id 'Dialog') { Click-Dialog 'CloseButton' }
        Assert (-not (Find-Name 'Something went wrong')) 'An error was shown.'
    }
    Step 'Each profile can be chosen' {
        Open-Page 'Optimize'; Expand-Element (Get-Id 'AllProfiles'); Start-Sleep -Milliseconds 700
        foreach ($p in @{ Gaming = 'Balanced, plus*' }, @{ Competitive = 'Gaming, plus an even mouse*' }, @{ Performance = 'Gaming, plus settings*' }, @{ BatterySaver = 'Longer time on battery*' }, @{ Privacy = 'Sends less*' }, @{ Minimal = 'Fewer things*' }, @{ Balanced = 'Safe everyday*' }, @{ Custom = 'Your own selection.' }, @{ Gaming = 'Balanced, plus*' }) {
            Select-Element (Get-Id "Profile$($p.Keys)"); Wait-TextOf 'ProfileText' $(if ($p.Custom) { $p.Custom } else { "*: $($p.Values)" })
        }
        Collapse-Element (Get-Id 'AllProfiles'); Start-Sleep -Milliseconds 500
    }
    Step 'Review shows before and after, and Cancel changes nothing' {
        $review = Get-Id 'Review'; Assert $review.Current.IsEnabled 'Nothing to review: this PC already has every Gaming setting.'
        Open-Dialog $review; Wait-Text 'Highest risk: *'; Assert ([bool]((Get-Texts) -match [char]0x2192)) 'No before and after values.'
        Shot 'Review'; Click-Dialog 'CloseButton'; Assert (-not (Find-Name 'Applied * change*' 'Text')) 'Cancel applied something.'; Assert (Test-Button 'Review') 'The selection is gone.'
    }
    Step 'Apply, then the page shows it as applied' {
        Open-Dialog (Get-Id 'Review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Applied * change*'; Show-Configured
        Assert (-not (Get-Id 'Review').Current.IsEnabled) 'There is still something to apply.'
    }
    Step 'One tweak can be restored by itself' {
        # One at a time: two open ones do not fit into the window, and what is outside of it is not there
        Expand-Element (Get-Named 'Let the CPU rest*' 'Button'); Start-Sleep -Milliseconds 700; Shot 'Optimize'
        # Some PCs have the second one already, and then there is nothing to restore
        if (-not (Find-Name 'Restore Let*' 'Button')) { (Get-Named 'Let the CPU rest*' 'Button').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 500; Expand-Element (Get-Named 'Turn off power saving*' 'Button'); Start-Sleep -Milliseconds 700 }
        # On others neither was applied. Then take the first one that was
        if (-not (Find-Name 'Restore *' 'Button')) {
            $header = Get-All 'Text' | Where-Object { $_.Cached.Name -eq 'Applied by RemedyOS' } | Select-Object -First 1; $expand = $null
            while ($header -and -not $header.TryGetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$expand)) { $header = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($header) }
            Assert ([bool]$expand) 'No tweak is applied.'; $expand.Expand(); Start-Sleep -Milliseconds 700
        }
        $applied = @(Get-Texts | Where-Object { $_ -eq 'Applied by RemedyOS' }).Count
        Open-Dialog (Wait-For { Find-Name 'Restore *' 'Button' } 'a Restore button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
        [void](Wait-For { @(Get-Texts | Where-Object { $_ -eq 'Applied by RemedyOS' }).Count -eq $applied - 1 } 'exactly one tweak less that is applied' 6)
    }
    Step 'Changing a checkbox switches to Custom' {
        Select-Element (Get-Id 'GoalGaming'); Start-Sleep -Milliseconds 300
        Switch-Element (Wait-For { Find-Name 'Select *' 'CheckBox' } 'a checkbox'); Wait-TextOf 'ProfileText' 'Your own selection, starting from Gaming.'
        # The list stays as it was until the user asks for more
        Assert (-not (Find-Name 'Select *dark mode*' 'CheckBox')) 'The list changed by itself.'
        Invoke-Element (Wait-For { Find-Id 'ShowAll' } 'the link to every tweak'); [void](Wait-For { -not (Find-Id 'ShowAll') } 'the link to go away'); Wait-TextOf 'ProfileText' 'Your own selection.'
    }
    }
    if ($Part -eq 'Benchmark') {
    Step 'Benchmark can be stopped' {
        Open-Page 'Benchmark'; Select-Element (Get-Id 'TabTests'); Invoke-Element (Wait-For { Find-Id 'BenchPacing' } 'the single tests'); Invoke-Element (Wait-For { $b = Find-Id 'BenchStop'; if ($b -and $b.Current.IsEnabled) { $b } } 'the Stop button'); Wait-Text 'Cancelled'
    }
    Step 'Benchmark runs, shows a result, then compares with it' {
        # The sandbox only pretends to switch plans, so the result must name the plan that was really measured
        $real = (powercfg.exe /getactivescheme) -replace '^.*?\((.*)\).*$', '$1'
        [void](Wait-For { (Find-Id 'BenchAll').Current.IsEnabled } 'the buttons'); Invoke-Element (Get-Id 'BenchPacing'); Wait-Text "*, plan $real, *" 25
        Assert (-not (Find-Name 'Cancelled')) 'The old notice is still there.'; Assert (-not (Get-Id 'BenchCompare').Current.IsEnabled) 'Compare must be off in the sandbox.'
        [void](Wait-For { (Find-Id 'BenchAll').Current.IsEnabled } 'the buttons'); Invoke-Element (Get-Id 'BenchNetwork')
        # Some routers never answer, such as the ones of virtual PCs. Then the app has to say so
        [void](Wait-For { (Get-Texts) -match '^Lost packets$|^The router does not answer' } 'an answer about the router' 25); Shot 'Benchmark'
        if ((Get-Texts) -match '^The router does not answer') { '        The router of this PC does not answer, and the app says so.'; [void](Wait-For { (Find-Id 'BenchAll').Current.IsEnabled } 'the buttons'); Invoke-Element (Get-Id 'BenchPacing'); Start-Sleep 9 }
        else { [void](Wait-For { (Find-Id 'BenchAll').Current.IsEnabled } 'the buttons'); Invoke-Element (Get-Id 'BenchNetwork'); Start-Sleep 1 }
        [void](Wait-For { (Find-Id 'BenchAll').Current.IsEnabled } 'the second result' 25)
        Assert ([bool]((Get-Texts) -match 'last time|No real difference|^Was ')) 'The second result was not compared with the first.'
    }
    Step 'Benchmark: storage works on a PC that never ran it' {
        $folder = Join-Path $env:LOCALAPPDATA 'LilSmurffy\RemedyOs\Benchmark'; $was = Test-Path $folder
        Invoke-Element (Get-Id 'BenchStorage'); Wait-Text 'Reading small pieces' 60; Assert ((Test-Path $folder) -eq $was) 'The test left its folder behind.'
    }
    Step 'Themes, refresh time and log switch work' {
        Open-Page 'Settings'
        foreach ($name in 'Light', 'Dark', 'Same as Windows') {
            $theme = Get-Id 'Theme'; Expand-Element $theme; Select-Element (Wait-For { Find-Name $name 'ListItem' } $name); Start-Sleep -Milliseconds 500; Shot "Settings-$($name -replace ' ')"
            if ($name -eq 'Light') { Open-Page 'Dashboard'; Start-Sleep 1; Shot 'Dashboard-Light'; Open-Page 'Settings' }
        }
        $refresh = Get-Id 'Refresh'; $value = $refresh.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern)
        $value.SetValue(5); Assert ($value.Current.Value -eq 5) 'The refresh time was not kept.'; $value.SetValue(2)
        Switch-Element (Get-Id 'Logging'); Switch-Element (Get-Id 'Logging')
    }
    }
    if ($Part -eq 'Hardware') {
    Step 'Processor page: programs, power plan and page file' {
        Open-Page 'Processor'; Wait-Text 'Slowest processor state'; [void](Wait-For { (Get-Texts) -match '^\d[\d,.]* MB$|GB$' } 'the programs'); Shot 'Processor'
        $before = Get-TextOf 'PageFileState'
        Open-Dialog (Get-Id 'PageFileFixed'); Click-Dialog 'PrimaryButton'; Approve-Risk; Wait-Text 'Made 1 change'; Wait-TextOf 'PageFileState' '*8*192*'
        Open-Dialog (Get-Id 'PageFileRestore'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'; Wait-TextOf 'PageFileState' $before
        Assert ([bool](Find-Id 'TaskManager')) 'No Task Manager button.'
    }
    Step 'Graphics page: cards, screens and the undervolting guide' {
        Open-Page 'Graphics'; [void](Wait-For { (Get-TextOf 'GameChipText').Length -gt 0 } 'the graphics chips'); Expand-Element (Get-Id 'Undervolting'); Wait-Text '*never changes a voltage*'; Shot 'Graphics'
    }
    Step 'Storage page: cleaning asks first and deletes nothing in the sandbox' {
        Open-Page 'Storage'; Wait-Text 'TRIM'; [void](Wait-For { -not ((Get-Texts) -eq "Measuring$([char]0x2026)") } 'the sizes' 30)
        Assert (-not (Test-Button 'Clean')) 'Something is chosen by itself.'; Shot 'Storage'; Wait-Text 'Storage Sense'
        if (Get-Item "$env:SystemDrive\pagefile.sys" -Force -ErrorAction SilentlyContinue) { Wait-Text 'Page file' }   # can be on another drive
        $box = Get-All 'CheckBox' | Where-Object { $_.Cached.IsEnabled } | Select-Object -First 1
        if ($box) {
            Switch-Element $box; Open-Dialog (Wait-For { if (Test-Button 'Clean') { Find-Id 'Clean' } } 'the Clean button')
            Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'Deleting was possible without the tick.'; Shot 'Storage-Clean'
            Approve-Risk; Wait-Text 'Sandbox: nothing was deleted'
        }
        if (Test-Button 'EmptyBin') { Open-Dialog (Get-Id 'EmptyBin'); Click-Dialog 'CloseButton' }
    }
    Step 'Storage page: measures a folder, goes in and up' {
        Set-Text (Wait-For { Find-Id 'Folder' } 'Folder') $files; Invoke-Element (Get-Id 'FolderMeasure'); Wait-TextOf 'FolderText' '4.0 MB in total*'
        # The sentence above the list comes first, and a slow PC draws the list a moment later
        [void](Get-Sure { $texts = Get-Texts; ($texts -contains '3.0 MB') -and ($texts -contains '1.0 MB') } 'the right sizes, 3.0 MB and 1.0 MB')
        Invoke-Element (Wait-For { Find-Name 'Big' 'Button' } 'the Open button'); Wait-TextOf 'FolderText' '3.0 MB in total*'
        Invoke-Element (Get-Id 'FolderUp'); Wait-TextOf 'FolderText' '4.0 MB in total*'
        Invoke-Element (Get-Id 'LargeFiles'); Wait-TextOf 'FolderText' 'The * largest files*'; [void](Get-Sure { (Get-Texts) -contains '3.0 MB' } 'the largest file, with 3.0 MB'); Move-Page 100; Shot 'Storage-Large'
        Set-Text (Wait-For { Find-Id 'Folder' } 'Folder') 'Z:\nothing here'; Invoke-Element (Get-Id 'FolderMeasure'); Wait-Text 'There is no such folder'
    }
    }
    if ($Part -eq 'Network') {
    Step 'Network page: delay test' {
        Open-Page 'Network'; Wait-Text 'Adapters'; Set-Text (Wait-For { Find-Id 'PingTarget' } 'the address') '127.0.0.1'; Invoke-Element (Get-Id 'Ping'); Wait-Text '30 of 30 from 127.0.0.1, 0 % lost' 25; Shot 'Network'
        Wait-Text '*packets since Windows started*'; Expand-Element (Get-Id 'ConnectionHistory'); Move-Page 45; Shot 'Network-Delay'; Move-Page 100; Shot 'Network-Health'; Move-Page 0
        Expand-Element (Get-Id 'DriverSettings'); [void](Wait-For { (Get-TextOf 'DriverText') -match '^\d+ settings|offers no settings' } 'the driver settings'); Move-Page 80; Shot 'Network-Driver'; Move-Page 0
        # Contacts the DNS providers, so only when it is asked for
        if ($env:REMEDYOS_TEST_ONLINE) { Invoke-Element (Get-Id 'DnsCompare'); [void](Wait-For { (Get-TextOf 'DnsText').Length -gt 20 } 'the comparison' 60); Move-Page 60; Shot 'Network-DnsCompare'; Move-Page 0 }
        Set-Text (Wait-For { Find-Id 'PingTarget' } 'PingTarget') 'not a name!'; Invoke-Element (Get-Id 'Ping'); Wait-Text 'This is not a name or an address'
    }
    Step 'Network page: DNS can be changed and restored' {
        $was = @(Get-Texts | Where-Object { $_ -like 'IPv4: *. IPv6: *' })
        Open-Dialog (Wait-For { Find-Name 'Change the DNS servers of*' 'Button' } 'the DNS button')
        Select-Element (Wait-For { Find-Name 'Quad9*' 'RadioButton' } 'Quad9'); Shot 'Network-DNS'; Click-Dialog 'PrimaryButton'
        [void](Wait-For { Find-Name 'Change the DNS servers of *?' } 'the review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Made 2 changes'; Wait-Text 'IPv4: Quad9. IPv6: Quad9'
        Open-Dialog (Wait-For { Find-Name 'Restore the DNS servers of*' 'Button' } 'the restore button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 2 changes'
        [void](Wait-For { -not (Compare-Object $was @(Get-Texts | Where-Object { $_ -like 'IPv4: *. IPv6: *' })) } 'the old DNS servers')
        # Own servers are checked
        Open-Dialog (Get-Named 'Change the DNS servers of*' 'Button'); Select-Element (Wait-For { Find-Name 'Other servers' 'RadioButton' } 'Other servers'); Set-Text (Wait-For { Find-Id 'DnsV4' } 'the address box') '1.2.3.4.5'
        Click-Dialog 'PrimaryButton'; Wait-Text 'These addresses do not work'
    }
    }
    if ($Part -eq 'Services') {
    Step 'Services: change one, see it, restore it' {
        Open-List 'Services' 'Services'; Search-List 'Spooler'; Select-Row '*pooler*'
        $more = Get-TextOf 'ListMore'; foreach ($part in 'Service name: Spooler', 'Risk of disabling it: ', 'spoolsv.exe', 'Needs: RPCSS') { Assert ($more -like "*$part*") "The details miss '$part'." }
        Invoke-Element (Get-Id 'ListTree'); Wait-Text 'Needs these'; Wait-Text 'Remote Procedure Call (RPC) (running)'; Shot 'Services-Tree'; Click-Dialog 'CloseButton'
        Open-Dialog (Get-Id 'ListManual'); Click-Dialog 'PrimaryButton'; Wait-Text 'Made 1 change'; Wait-Text 'Changed by RemedyOS'
        Select-Row '*pooler*'; Assert ((Get-TextOf 'ListMore') -like '*Before RemedyOS changed it: *') 'The original is not shown.'; Shot 'Services'
        Select-Row '*pooler*'; Open-Dialog (Wait-For { if (Test-Button 'ListRestore') { Find-Id 'ListRestore' } } 'Restore original'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
        [void](Wait-For { -not ((Get-Texts) -eq 'Changed by RemedyOS') } 'the mark to go away')
    }
    Step 'Services: disabling a part of Windows needs an extra tick' {
        # Parts of Windows with a note about what stops working. The first that is not disabled on this PC anyway
        $part = @('Spooler', 'lfsvc', 'WSearch', 'SysMain', 'Themes') | Where-Object { $s = Get-CimInstance Win32_Service -Filter "Name='$_'"; $s -and $s.StartMode -ne 'Disabled' } | Select-Object -First 1; Assert ([bool]$part) 'No service to try it with.'
        $row = "*$((Get-CimInstance Win32_Service -Filter "Name='$part'").DisplayName)*"; Search-List $part; Select-Row $row; Open-Dialog (Get-Id 'ListOff'); [void](Wait-For { Find-Id 'AcceptRisk' } 'the extra tick' 6)
        # Offered and already ticked, unless Windows makes no restore points on this PC
        $on = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore' -ErrorAction SilentlyContinue).RPSessionInterval -ne 0; $box = if ($on) { Get-Id 'RestorePointFirst' } else { Find-Id 'RestorePointFirst' }
        Assert ([bool]$box -eq $on) 'The restore point is offered wrongly.'
        if ($box) { Assert ($box.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On') 'The restore point is not ticked.' }
        Shot 'Services-Risk'; Approve-Risk; Wait-Text 'Made 1 change'
        Select-Row $row; Open-Dialog (Wait-For { if (Test-Button 'ListRestore') { Find-Id 'ListRestore' } } 'Restore original'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
    }
    Step 'Services: security services cannot be changed' {
        Search-List 'MpsSvc'; Select-Row '*irewall*'; foreach ($b in 'ListManual', 'ListOff', 'ListOn') { Assert (-not (Test-Button $b)) "$b is possible for the firewall." }
        Assert ((Get-TextOf 'ListMore') -like '*Protected: belongs to*') 'It does not say why.'
    }
    }
    if ($Part -eq 'Startup') {
    $noTasks = (Get-CimInstance Win32_Service -Filter "Name='Schedule'").StartMode -eq 'Disabled'
    Step 'Startup apps: anti-cheat and Windows Security cannot be switched' {
        Open-Page 'Startup'; Wait-List
        if ($noTasks) { Select-Element (Get-Id 'TabSignInTasks'); Wait-Text '*Task Scheduler of Windows is disabled*'; '        Task Scheduler is disabled on this PC, so the lists of tasks were not tested.' }
        foreach ($tab in @(if (-not $noTasks) { 'SignInTasks' }) + 'OwnServices', 'Startup') { Open-Tab $tab; Assert (@(Get-Rows).Count -gt 0 -or $tab -eq 'OwnServices') "$tab is empty."; Shot "Startup-$tab" }
        foreach ($name in 'Riot Vanguard', 'SecurityHealth') {
            Search-List $name; Start-Sleep -Milliseconds 300; if (-not @(Get-Rows)) { continue }   # not on every PC
            Select-Row '*'; foreach ($b in 'ListOff', 'ListOn') { Assert (-not (Test-Button $b)) "$b is possible for $name." }
            Assert ((Get-TextOf 'ListMore') -like '*Protected: belongs to*') 'It does not say why.'; Shot 'Services-Protected'
        }
    }
    Step 'What is ticked stays ticked when the list is read again, and what is not stays so' {
        Open-Page 'Startup'; Wait-List; Search-List ''
        foreach ($row in Get-Rows) { $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).RemoveFromSelection() }   # ticked by the step before
        foreach ($round in 1..3) {
            Select-Row '*'; Invoke-Element (Wait-For { Find-Id 'ListReload' } 'the button'); Start-Sleep -Milliseconds 300; Wait-List; Start-Sleep -Seconds 2
            Assert ([bool]((Get-Texts) -like '1 selected*')) "Round ${round}: the selection is gone."
            Select-Row '*' -Off; Invoke-Element (Wait-For { Find-Id 'ListReload' } 'the button'); Start-Sleep -Milliseconds 300; Wait-List; Start-Sleep -Seconds 1
            Assert (-not ((Get-Texts) -match '^\d+ selected')) "Round ${round}: something is ticked that was not."
        }
    }
    Step 'Startup apps and tasks: switch one off and restore it' {
        foreach ($tab in @('Startup') + @(if (-not $noTasks) { 'Tasks' })) {
            Open-Page $tab; Wait-List; Search-List ''
            $row = @(Get-Rows | Where-Object { $_.Current.Name -match ', (On|Enabled)$' })[0]
            if (-not $row) { continue }
            $name = $row.Current.Name -replace ', (On|Enabled)$'
            Select-Row ((Escape $name) + ', *'); Open-Dialog (Get-Id 'ListOff'); if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' }; Wait-Text 'Made 1 change'
            [void](Get-Row ((Escape $name) + ', *Disabled*')); Shot "Services-$tab"
            Select-Row ((Escape $name) + ', *'); Open-Dialog (Wait-For { if (Test-Button 'ListRestore') { Find-Id 'ListRestore' } } 'Restore original'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
        }
    }
    }
    if ($Part -eq 'Apps') {
    Step 'Apps: every list opens, and programs are only listed' {
        Open-List 'Apps' 'Apps'; Assert (-not (Find-Id 'TabNewAccounts')) 'The apps for new accounts are shown without the advanced view.'; Shot 'Apps'
        Assert (-not (Test-Button 'ListRemove')) 'Something is chosen by itself.'; Wait-Text 'Everything stays until you select it for removal and approve the review'
        foreach ($tab in 'WindowsExtras', 'HardwareTools') { Select-Element (Get-Id "Tab$tab"); Start-Sleep -Milliseconds 800; if ($tab -eq 'WindowsExtras') { [void](Wait-For { @(Get-Texts) -match 'optional app of windows|from microsoft' } 'the kinds of apps'); Start-Sleep 2 }; Shot "Apps-$tab" }
        Open-Tab 'Programs'; Assert (@(Get-Rows).Count -gt 0) 'No programs.'; Shot 'Apps-Programs'; Select-Row '*'; Assert (-not (Test-Button 'ListRemove')) 'Programs must not have a Remove button.'; Assert (Test-Button 'ListSettings') 'No way to Windows Settings.'
    }
    Step 'Apps for new accounts are only listed, and only in the advanced view' {
        Open-Page 'Settings'; Switch-Element (Get-Id 'Advanced'); Open-Page 'Apps'; Select-Element (Wait-For { Find-Id 'TabNewAccounts' } 'the tab'); Start-Sleep 1; Shot 'Apps-NewAccounts'
        if (@(Get-Rows).Count) { Select-Row '*'; Assert (-not (Test-Button 'ListRemove')) 'They could be removed.' }
    }
    Step 'Windows features are listed with their state' { Open-Page 'Features'; Wait-List; Assert (@(Get-Rows).Count -gt 0) 'No features.'; Shot 'Features' }
    Step 'Apps: remove one, then install it again on the Recovery page' {
        # A new Windows has no apps of other companies yet, and a server has none that can go at all
        Open-Page 'Apps'; $tab = foreach ($t in 'Apps', 'WindowsExtras') { Open-Tab $t; Start-Sleep -Milliseconds 500; if (@(Get-Rows).Count) { Select-Row '*'; if (Test-Button 'ListRemove') { $t; break } } }
        if (-not $tab) { '        No app here can be removed, so none was.'; return }
        $count = Get-TextOf 'ListCount'; $name = ((Get-TextOf 'ListMore') -split "`r?`n")[0]
        Open-Dialog (Get-Id 'ListRemove'); Approve-Risk; Wait-Text 'Removed 1 app'; [void](Wait-For { (Get-TextOf 'ListCount') -ne $count } 'the list to get shorter')
        Open-Page 'Recovery'; Invoke-Element (Wait-For { Find-Name "Install $name again" 'Button' } 'the Install button'); Wait-Text "$name is installed again"
    }
    }
    if ($Part -eq 'Registry') {
    Step 'Registry: hidden until advanced mode is on' {
        Assert (-not (Find-Id 'NavRegistry')) 'It is already there.'; Open-Page 'Settings'; Switch-Element (Get-Id 'Advanced'); Open-Page 'Registry'; Wait-TextOf 'RegNote' 'Choose a key.'
    }
    Step 'Registry: new key and value, edit, undo and redo' {
        function Go([string]$Path) { Set-Text (Wait-For { Find-Id 'RegPath' } 'RegPath') $Path; Invoke-Element (Get-Id 'RegGo'); [void](Wait-For { (Get-Value (Get-Id 'RegPath')) -eq $Path -and (Get-TextOf 'RegNote') -match 'key|value' } "the key $Path") }
        function Wait-Value([string]$Text) { [void](Wait-For { (Get-Texts) -contains $Text } "the value $Text") }
        Go 'HKCU\Software'; Open-Dialog (Get-Id 'RegNewKey'); Set-Text (Wait-For { Find-Id 'RegKeyName' } 'RegKeyName') 'RemedyOsUiTest'; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Name 'Make this key?' } 'the review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Made 1 change'
        Go 'HKCU\Software\RemedyOsUiTest'
        Open-Dialog (Get-Id 'RegNewValue'); Set-Text (Wait-For { Find-Id 'RegValueName' } 'RegValueName') 'Test'; Set-Text (Wait-For { Find-Id 'RegValueText' } 'RegValueText') 'one'; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Name 'Make this value?' } 'the review'); Click-Dialog 'PrimaryButton'; Wait-Value 'one'
        Select-Element (Wait-For { Find-Name 'Test, *' 'ListItem' } 'the value'); Open-Dialog (Wait-For { if (Test-Button 'RegEdit') { Find-Id 'RegEdit' } } 'Edit'); Set-Text (Wait-For { Find-Id 'RegValueText' } 'RegValueText') 'two'; Click-Dialog 'PrimaryButton'
        [void](Wait-For { Find-Name 'Change this value?' } 'the review'); Shot 'Registry-Review'; Click-Dialog 'PrimaryButton'; Wait-Value 'two'
        Open-Dialog (Get-Id 'RegUndo'); Click-Dialog 'PrimaryButton'; Wait-Value 'one'; Open-Dialog (Wait-For { if (Test-Button 'RegRedo') { Find-Id 'RegRedo' } } 'Redo'); Click-Dialog 'PrimaryButton'; Wait-Value 'two'; Shot 'Registry'
        Select-Element (Wait-For { Find-Name 'Test, *' 'ListItem' } 'the value'); Open-Dialog (Wait-For { if (Test-Button 'RegDelete') { Find-Id 'RegDelete' } } 'Delete value'); Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Find-Name 'Test, *' 'ListItem') } 'the value to go away')
    }
    }
    if ($Part -in 'Power', 'PowerCompare') {
    function Select-Option([string]$Box, [string]$Name) { Expand-Element (Get-Id $Box); Select-Element (Wait-For { Find-Name $Name 'ListItem' } $Name); Start-Sleep -Milliseconds 500 }
    function Open-More([string]$Id) { Invoke-Element (Get-Id 'PowerMore'); Open-Dialog (Wait-For { Find-Id $Id } $Id) }
    function New-Copy { Open-Dialog (Get-Id 'PowerCopy'); Set-Text (Wait-For { Find-Id 'PowerName' } 'PowerName') 'Quiet evening'; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Name 'Make this power plan?' } 'the review'); Click-Dialog 'PrimaryButton'; Wait-Text 'RemedyOS made this copy*' }
    }
    if ($Part -eq 'Power') {
    Step 'Power Management shows the plan in use, and searches the hidden settings' {
        Open-Page 'Power'; Wait-TextOf 'PowerSummary' '* settings, * more that Windows hides'; Wait-Text 'Speed of the processor'; Shot 'Power'
        Set-Text (Wait-For { Find-Id 'PowerSearch' } 'PowerSearch') 'concurrency'; Wait-TextOf 'PowerSummary' '* setting*'; [void](Wait-For { (Get-Texts) -notcontains 'Speed of the processor' } 'the search'); Set-Text (Wait-For { Find-Id 'PowerSearch' } 'PowerSearch') 'qqqq'; Wait-TextOf 'PowerSummary' 'Nothing fits.'; Set-Text (Wait-For { Find-Id 'PowerSearch' } 'PowerSearch') ''
    }
    Step 'A copy is made with a name, and a value in it is changed and put back' {
        New-Copy
        Open-Dialog (Wait-For { Find-Name 'Slowest processor state*' 'ListItem' } 'the setting'); Set-Text (Wait-For { Get-All 'Edit' (Find-Id 'PowerAc') | Select-Object -First 1 } 'the box for the value') '95'; Shot 'Power-Edit'; Click-Dialog 'PrimaryButton'
        [void](Wait-For { Find-Name 'Change the plan "Quiet evening"?' } 'the review'); Assert (-not (Test-Button 'PrimaryButton')) 'A risky value has no extra tick.'; Shot 'Power-Review'; Switch-Element (Get-Id 'AcceptRisk'); Click-Dialog 'PrimaryButton'
        [void](Wait-For { Find-Name 'Slowest processor state*plugged in 95 %*changed by RemedyOS' 'ListItem' } 'the new value')
        Open-More 'PowerRestore'; Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Find-Name '*changed by RemedyOS' 'ListItem') } 'the original')
    }
    }
    if ($Part -eq 'PowerCompare') {
    Step 'Compare shows only what is different, and the copy can be used, left and removed' {
        Open-Page 'Power'; Wait-TextOf 'PowerSummary' '* settings, *'; New-Copy
        Select-Option 'PowerCompare' 'Balanced*'; Wait-TextOf 'PowerSummary' '* different setting*'; Shot 'Power-Compare'; Select-Option 'PowerCompare' 'Compare with*'
        Open-Dialog (Get-Id 'PowerUse'); Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Test-Button 'PowerUse') } 'the copy to be in use')
        Open-Page 'Recovery'; Open-Page 'Power'; Select-Option 'PowerPlanChoice' 'Balanced*'; Open-Dialog (Wait-For { if (Test-Button 'PowerUse') { Find-Id 'PowerUse' } } 'Use this plan'); Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Test-Button 'PowerUse') } 'Balanced to be in use')
        Select-Option 'PowerPlanChoice' 'Quiet evening*'; Wait-Text 'RemedyOS made this copy*'; Open-More 'PowerRemove'; Switch-Element (Get-Id 'AcceptRisk'); Click-Dialog 'PrimaryButton'; [void](Wait-For { (Get-Texts) -notcontains 'RemedyOS made this copy, so you can try things here without touching your own plan.' } 'the copy to go away')
    }
    }
    if ($Part -eq 'RegistrySearch') {
    Step 'Registry: hidden until advanced mode is on' {
        Assert (-not (Find-Id 'NavRegistry')) 'It is already there.'; Open-Page 'Settings'; Switch-Element (Get-Id 'Advanced'); Open-Page 'Registry'; Wait-TextOf 'RegNote' 'Choose a key.'
    }
    Step 'Registry: search, filter, and keys that cannot be changed' {
        function Open-More([string]$Id) { $more = Get-Id 'MoreButton'; Invoke-Element $more; $item = Wait-For { Find-Id $Id } $Id; Open-Dialog $item }
        Set-Text (Wait-For { Find-Id 'RegPath' } 'RegPath') 'HKCU\Control Panel\Desktop'; Invoke-Element (Get-Id 'RegGo'); [void](Wait-For { Find-Name 'WallPaper, *' 'ListItem' } 'the values')
        Set-Text (Wait-For { Find-Id 'RegFilter' } 'RegFilter') 'WallpaperStyle'; [void](Get-Sure { $names = @(Get-All 'ListItem' | ForEach-Object { $_.Cached.Name }); ($names -like 'WallpaperStyle, *') -and -not ($names -like 'CursorBlinkRate, *') } 'the filter to show WallpaperStyle and hide CursorBlinkRate')
        Open-More 'RegSearch'; Set-Text (Wait-For { Find-Id 'RegSearchBox' } 'RegSearchBox') 'CursorBlinkRate'; Click-Dialog 'PrimaryButton'; Wait-TextOf 'RegSearchText' '1 result* for "CursorBlinkRate"*'; Shot 'Registry-Search'; Invoke-Element (Get-Id 'RegSearchClose')
        Set-Text (Wait-For { Find-Id 'RegPath' } 'RegPath') 'HKLM\SOFTWARE\Microsoft\Windows Defender'; Invoke-Element (Get-Id 'RegGo'); Wait-TextOf 'RegNote' '*does not change it*'; Assert (-not (Test-Button 'RegNewValue')) 'Defender could be changed.'
        Set-Text (Wait-For { Find-Id 'RegPath' } 'RegPath') 'HKLM\No\Such\Key'; Invoke-Element (Get-Id 'RegGo'); Wait-Text 'There is no such key'
    }
    }
    if ($Part -eq 'Palette') {
    function Open-Palette([string]$Text) { Invoke-Element (Get-Id 'OpenPalette'); Set-Text (Wait-For { Find-Id 'PaletteBox' } 'the box to type in') $Text; Start-Sleep -Milliseconds 300 }
    Step 'Command palette finds a tweak and opens it' {
        Open-Page 'Settings'; Open-Palette 'game mode'; Shot 'Palette'
        Invoke-Element (Wait-For { Find-Name '*Game Mode*, Tweak' 'ListItem' } 'the tweak'); Wait-Text 'Turn on Game Mode'; Assert (-not (Find-Id 'PaletteBox')) 'The palette stayed open.'
    }
    Step 'Command palette opens pages by other words, runs actions, and says when nothing fits' {
        Open-Palette 'dns'; Invoke-Element (Wait-For { Find-Name 'DNS servers, Network' 'ListItem' } 'DNS servers'); Wait-Text 'Adapters'
        Open-Palette 'light theme'; Invoke-Element (Wait-For { Find-Name 'Switch to the light theme, Action' 'ListItem' } 'the action'); [void](Wait-For { (Get-Setting 'Theme') -eq 'Light' } 'the light theme'); Shot 'Palette-Light'
        Open-Palette 'qqqq'; Wait-Text 'Nothing fits.*'; Set-Text (Wait-For { Find-Id 'PaletteBox' } 'PaletteBox') 'about'; Invoke-Element (Wait-For { Find-Name 'About, Help' 'ListItem' } 'Help by its old name'); Wait-Text 'What RemedyOS does not do'
    }
    Step 'Another accent color is taken over at once and kept' {
        Open-Page 'Settings'; Select-Element (Wait-For { Find-Name 'Indigo' 'ListItem' } 'Indigo'); [void](Wait-For { (Get-Setting 'Accent') -eq 'Indigo' } 'the color to be saved'); Start-Sleep -Milliseconds 400; Shot 'Settings-Indigo'
        Switch-Element (Get-Id 'ReduceMotion'); [void](Wait-For { Get-Setting 'ReduceMotion' } 'the switch to be saved'); Switch-Element (Get-Id 'ReduceMotion')
    }
    }
    if ($Part -eq 'Recovery') {
    Step 'Recovery: snapshot, compare, restore points, power plan file' {
        Open-Page 'Recovery'; Wait-Text 'Windows restore points'; Invoke-Element (Get-Id 'TakeSnapshot'); Wait-Text 'Snapshot of * states saved' 40
        $box = Wait-For { Find-Id 'Snapshots' } 'the list of snapshots'; Expand-Element $box; Select-Element (Wait-For { Find-Name 'RemedyOs-snapshot-*' 'ListItem' } 'the snapshot'); Start-Sleep -Milliseconds 400
        Invoke-Element (Get-Id 'CompareSnapshot'); Wait-Text 'Nothing changed since the snapshot' 40; Shot 'Recovery-Modules'
        Invoke-Element (Get-Id 'MakeRestorePoint'); Wait-Text 'Not available in the sandbox*'
        Invoke-Element (Get-Id 'ExportPlan'); Wait-Text 'Power plan saved'; Assert (@(Get-ChildItem (Join-Path $script:Data 'Files') -Filter *.pow).Count -eq 1) 'No power plan file.'
    }
    }
    if ($Part -eq 'Repair') {
    Step 'A damaged record is shown on Home and explained where it can be repaired' {
        Wait-Text 'The saved originals cannot be read'; Invoke-Element (Get-Id 'PendingRecovery'); Wait-Text 'Saved originals are damaged'; Wait-TextOf 'CheckText' '1 problem with the saved originals'
        Assert (-not (Get-Id 'RestoreAll').Current.IsEnabled) 'There is nothing readable to restore.'; Assert (-not (Find-Name 'None. RemedyOS has nothing to put back.' 'Text')) 'It claims that nothing was saved.'; Shot 'Recovery-Damaged'
    }
    Step 'Repair goes back to the copy, and then the original can be restored' {
        Open-Dialog (Get-Id 'Repair'); Shot 'Recovery-Repair'; Click-Dialog 'PrimaryButton'; Wait-Text 'Repaired 1 record'; Wait-TextOf 'CheckText' 'Checked: the saved original can go back.'
        Assert (-not (Find-Id 'Repair')) 'Repair is still offered.'; Shot 'Recovery-Repaired'
        Open-Dialog (Get-Id 'RestoreAll'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'; Wait-Text 'None. RemedyOS has nothing to put back.'
    }
    Step 'A recovery file is chosen, reviewed, taken over and restored' {
        Invoke-Element (Get-Id 'ImportRecovery'); Select-File $recovery
        [void](Wait-For { Find-Name 'Take over 1 saved original?' } 'the review'); Shot 'Recovery-Import'; Click-Dialog 'PrimaryButton'; Wait-Text '1 original taken over'
        Open-Dialog (Get-Id 'RestoreAll'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
    }
    Step 'Other files are refused, and a power plan is not really added in the sandbox' {
        Invoke-Element (Get-Id 'ImportRecovery'); Select-File (Join-Path $script:Data 'settings.json'); Wait-Text 'Could not read this file'; Wait-Text 'This is not a recovery file*'
        Invoke-Element (Get-Id 'ExportPlan'); Wait-Text 'Power plan saved'; $plan = (Get-ChildItem (Join-Path $script:Data 'Files') -Filter *.pow | Select-Object -First 1).FullName
        Invoke-Element (Get-Id 'ImportPlan'); Select-File $plan; [void](Wait-For { Find-Name 'Add this power plan to Windows?' } 'the question'); Click-Dialog 'PrimaryButton'; Wait-Text 'Not available in the sandbox*'
    }
    }
    # A game has to have a profile before RemedyOS offers to play with it
    # With a power plan that is not in use, so that there is something to switch on also where all the settings fit already
    function Select-OtherPlan {
        $box = Get-Id 'SessionPlan'; Expand-Element $box; Start-Sleep -Milliseconds 400
        $plans = @(Get-All 'ListItem' $box); Assert ($plans.Count -ge 2) 'There is no power plan.'; $active = "$(powercfg /getactivescheme)" -replace '^.*\(' -replace '\).*$'
        $other = $plans | Select-Object -Skip 1 | Where-Object { $_.Current.Name -ne $active } | Select-Object -Last 1; Assert ([bool]$other) 'There is only one power plan.'; $other.Current.Name; Select-Element $other; Start-Sleep -Milliseconds 300
    }
    function Save-GameProfile { Open-Dialog { Find-Name "Set up gaming profile for $gameName" 'Button' }; if ($isServer) { [void](Select-OtherPlan) }; Shot 'Games-Profile'; Click-Dialog 'PrimaryButton'; Wait-Text 'Gaming profile saved' }
    if ($Part -eq 'Games') {
    Step 'This PC as it was before Valorant Optimizer, so that there is something to change' {
        Open-Page 'Recovery'; Wait-Text 'Saved originals'
        if ($import = Find-Id 'ImportLegacy') { Invoke-Element $import; Wait-Text 'Imported * original value*' }
        if ((Get-Id 'RestoreAll').Current.IsEnabled) { Restore-All }
    }
    Step 'Settings: check for updates' {
        Open-Page 'Settings'
        # With or without a connection there has to be an answer
        Invoke-Element (Get-Id 'CheckUpdates'); [void](Wait-For { (Get-TextOf 'UpdateText') -match 'has not published|newest version|is available|could not be reached' } 'an answer' 25); Shot 'Settings-Modules'
    }
    }
    if ($Part -eq 'Updates') {
    Step 'A new version is found and loaded at the start, and its notes are shown' {
        Invoke-Element (Wait-For { Find-Id 'NoticeButton' } 'the notice about the new version' 30); Wait-TextOf 'UpdateText' 'Version 99.0.0 is loaded and checked*'; Wait-Text '*A made-up version for this test*'
        Assert (Test-Path (Join-Path $script:Data 'Update\RemedyOs-99.0.0-win-*-portable.zip')) 'The file is not there.'; [void](Wait-For { -not (Get-Id 'UpdateNow').Current.IsOffscreen } 'the new version without scrolling' 5); Shot 'Settings-Update'
    }
    Step 'An update is reviewed first, and the sandbox does not install it' {
        Open-Dialog (Get-Id 'UpdateNow'); Wait-Text '*99.0.0, *MB from GitHub'; Shot 'Settings-UpdateReview'; Click-Dialog 'CloseButton'
        Open-Dialog (Get-Id 'UpdateNow'); Click-Dialog 'PrimaryButton'; Wait-TextOf 'UpdateText' '*In the sandbox it is not installed*'
    }
    Step 'A file that is not the announced one is refused' {
        Get-ChildItem (Join-Path $script:Data 'Update') | Remove-Item
        Get-ChildItem $script:Data -Filter 'RemedyOs-99.0.0-*' | ForEach-Object { [IO.File]::WriteAllBytes($_.FullName, [byte[]]::new($_.Length)) }
        Open-Dialog (Get-Id 'UpdateNow'); Click-Dialog 'PrimaryButton'; Wait-TextOf 'UpdateText' '*could not be loaded*checksum is different*'; Assert (-not (Get-ChildItem (Join-Path $script:Data 'Update'))) 'Something of the wrong file is left.'
    }
    Step 'Automatic updates can be switched off' {
        Switch-Element (Get-Id 'AutomaticUpdates'); [void](Wait-For { -not (Get-Setting 'AutomaticUpdates') } 'the switch to be saved')
        Stop-App; Start-App (Resolve-Path $Exe).Path; [void](Wait-For { Find-Id 'NextStep' } 'Home' 30); Start-Sleep 3; Assert (-not (Find-Id 'NoticeButton')) 'It looked for a new version all the same.'
        Open-Page 'Settings'; Wait-TextOf 'UpdateText' 'Not checked yet.'
    }
    }
    if ($Part -eq 'Games') {
    Step 'Games: session settings, then a whole session with a program that ends by itself' {
        Open-Page 'Games'; Save-GameProfile; Open-Dialog { Find-Name "* profile: $gameName" 'Button' }; Shot 'Games-Session'; if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' }
        Wait-Text 'The settings are on. Start the game now.*'; Start-Process $game -WindowStyle Hidden; Wait-Text 'The game is running.*'; Shot 'Games'; Wait-Text 'The session ended' 25; Wait-Text 'Your own settings are back.'
        Assert ([bool](Select-String -Path (Join-Path $script:Data 'Logs\remedyos.log') -Pattern "Session for $gameName" -SimpleMatch -Quiet)) 'The session is not in the log.'
    }
    Step 'Closing RemedyOS during a session ends the session first' {
        Open-Dialog { Find-Name "* profile: $gameName" 'Button' }; if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' }
        Wait-Text 'The settings are on. Start the game now.*'
        # The next step closes the window and fails if that takes too long or does not end cleanly
    }
    }
    if ($Part -eq 'Library') {
    function Open-Menu([string]$Item) { Invoke-Element (Wait-For { Find-Name $gameName 'Button' } 'the More button'); $script:Item = Wait-For { Find-Name $Item 'MenuItem' } "'$Item' in the menu"; $script:Item }
    Step 'A session that was cut off is shown, blocks a new one, and ends with one button' {
        Open-Page 'Games'; Wait-Text 'A session was cut off'; Shot 'Games-Leftover'
        # A game whose program is unknown can be told which one it is
        $texts = Get-Texts; for ($i = 1; $i -lt $texts.Count; $i++) { if ($texts[$i] -like 'Its program is not known yet*') { Assert ([bool](Find-Name $texts[$i - 1] 'Button')) "$($texts[$i - 1]) has no menu." } }
        Save-GameProfile; Invoke-Element (Wait-For { Find-Name "* profile: $gameName" 'Button' } 'our game'); Wait-Text 'End the earlier session first'
        Invoke-Element (Get-Id 'EndLeftover'); Wait-Text 'Restored 1 change'; [void](Wait-For { -not (Find-Id 'EndLeftover') } 'the message to go away')
    }
    Step 'Fast graphics for one game is set and taken back' {
        Invoke-Element (Wait-For { Find-Name $gameName 'Button' } 'the More button'); [void](Wait-For { Find-Name "Change gaming profile of $gameName" 'MenuItem' } 'the menu'); $use = Find-Optional "Use the fast graphics card for $gameName" 'MenuItem'
        if (-not $use) { Invoke-Element (Get-Named $gameName 'Button'); '        Not tried here: this PC does not have two graphics chips.'; return }
        Open-Dialog $use; Click-Dialog 'PrimaryButton'; Wait-Text '*set by RemedyOs*'
        Open-Dialog (Open-Menu "Restore the graphics preference of $gameName"); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'; Wait-Text '*Windows decides which graphics card it uses*'
    }
    Step 'Measuring frames says when the game is not running, and when it shows none' {
        Invoke-Element (Open-Menu "Measure the frames of $gameName"); Wait-Text '*is not running. Start the game first.*'
        $admin = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators'); if (-not $admin) { '        Not tried here: frames can only be measured with administrator rights.'; return }
        Start-Process $game -WindowStyle Hidden; Invoke-Element (Open-Menu "Measure the frames of $gameName"); Invoke-Element (Wait-For { Find-Id 'StopMeasuring' } 'Stop'); Wait-Text 'No frames were seen'
    }
    Step 'A game is added from a file, stays after looking again, and is removed' {
        $second = Join-Path $script:Data "Second$PID.exe"; Copy-Item $game $second
        Invoke-Element (Get-Id 'AddGame'); Select-File $second; Wait-Text "Second$PID"; Invoke-Element (Get-Id 'AddGame'); Select-File $second; Wait-Text 'Already in the list'
        Invoke-Element (Get-Id 'ReloadGames'); Start-Sleep 2; Wait-Text "Second$PID"; Assert ((Get-Setting 'Games').Count -eq 2) 'It was not saved.'
        Invoke-Element (Wait-For { Find-Name "Second$PID" 'Button' } 'the More button'); Invoke-Element (Wait-For { Find-Name "Remove Second$PID from this list" 'MenuItem' } 'Remove'); [void](Wait-For { -not (Find-Name "Second$PID" 'Text') } 'the game to go away')
        Assert (Test-Path $second) 'Removing it from the list deleted the program.'
    }
    }
    if ($Part -eq 'Covers') {
    Step 'The library shows every game with a cover, and finds one by its name' {
        Open-Page 'Games'; Wait-Text $gameName; Start-Sleep 3; $all = Get-TextOf 'GameCount'; Assert ($all -like '* game*') "It says '$all'."; Shot 'Covers'
        Set-Text (Wait-For { Find-Id 'GameSearch' } 'GameSearch') $gameName; Wait-Text $gameName; [void](Wait-For { $all -eq '1 game' -or (Get-TextOf 'GameCount') -like '1 of *' } 'one game'); Assert (@(Get-All 'Button' | Where-Object { $_.Cached.Name -like 'About *' }).Count -eq 1) 'Other games are still shown.'
        Set-Text (Wait-For { Find-Id 'GameSearch' } 'GameSearch') 'no such game'; [void](Wait-For { -not (Find-Name $gameName 'Button') } 'the game to go away'); Set-Text (Wait-For { Find-Id 'GameSearch' } 'GameSearch') ''; Wait-TextOf 'GameCount' $all
    }
    Step 'Play says how it would start the game, and the sandbox starts none' {
        Invoke-Element (Wait-For { Find-Name "Play $gameName through its own program" 'Button' } 'Play'); Wait-Text "$gameName was not started"; Wait-Text 'The sandbox starts no games*'
        Assert (-not (Get-Process ([IO.Path]::GetFileNameWithoutExtension($game)) -ErrorAction SilentlyContinue)) 'The game is running.'
        Open-Dialog (Get-Named "About $gameName" 'Button'); Wait-Text 'Through its own program. RemedyOS adds no options of its own'; Click-Dialog 'CloseButton'
    }
    }
    if ($Part -eq 'SessionChoice') {
    function Open-Menu([string]$Item) { Invoke-Element (Wait-For { Find-Name $gameName 'Button' } 'the More button'); $script:Item = Wait-For { Find-Name $Item 'MenuItem' } "'$Item' in the menu"; $script:Item }
    Step 'Session settings are kept, and End now puts everything back' {
        # On the first visit RemedyOS looks for programs, and then reads the games again
        Open-Page 'Games'; Start-Sleep 4; Open-Dialog { Find-Name "Set up gaming profile for $gameName" 'Button' }; $boxes = @(Get-All 'CheckBox' (Get-Id 'Dialog')); Assert ($boxes.Count -gt 1) 'There is nothing to choose.'
        foreach ($b in $boxes) { $on = $b.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On'; if ($on -ne ($b.Cached.Name -eq 'Turn on Game Mode')) { Switch-Element $b } }
        Shot 'Games-Settings'; Click-Dialog 'PrimaryButton'; [void](Wait-For { "$((Get-Setting 'GameProfiles').'added-0123456789')" -eq 'game-mode' } 'the choice to be saved' 5)
        Open-Dialog { Find-Name "* profile: $gameName" 'Button' }; Click-Dialog 'PrimaryButton'; Wait-Text 'The settings are on. Start the game now.*'; Invoke-Element (Get-Id 'EndSession'); Wait-Text 'The session ended'; Wait-Text 'Your own settings are back.'
    }
    Step 'A profile that is there can be changed from the menu of the game' {
        Open-Dialog (Open-Menu "Change gaming profile of $gameName"); [void](Wait-For { Find-Name "Gaming profile for $gameName" } 'the profile'); Click-Dialog 'CloseButton'
    }
    }
    if ($Part -eq 'Measured') {
    function Open-Menu([string]$Item, [string]$Of = $gameName) { Invoke-Element (Wait-For { Find-Name $Of 'Button' } 'the More button'); Wait-For { Find-Name $Item 'MenuItem' } "'$Item' in the menu" }
    Step 'Earlier measurements are listed, drawn and explained' {
        Open-Page 'Benchmark'; Open-GameTab 'Recordings'; $list = Wait-For { Find-Id 'Runs' } 'the measurements'; $rows = Wait-For { $r = @(Get-All 'ListItem' $list); if ($r.Count -ge 6) { , $r } } 'six measurements'
        Assert ($rows[0].Current.Name -like '*average 148 FPS*') "The newest is not first: $($rows[0].Current.Name)"
        Shot 'Games-Recordings'; Select-Element $rows[5]; Invoke-Element (Get-Id 'AnalyseRun'); Wait-TextOf 'ReportTitle' '*21,240 frames*'; Wait-Text 'There is no earlier measurement*'
        Open-GameTab 'Recordings'; Select-Element @(Get-All 'ListItem' (Find-Id 'Runs'))[0]; Open-GameTab 'Analysis'; Wait-TextOf 'ReportTitle' '*26,640 frames*'; Wait-Text '*more than two rounds of the same game usually differ*'
        Move-Page 0; Shot 'Games-Analysis'; Move-Page 100; Shot 'Games-Compare'
        Open-GameTab 'Statistics'; Wait-Text '*FPS in the middle, from 118 to 148'; Assert ((Get-Id 'TrendChart').Current.Name -like '*Average: lowest 118 FPS, highest 148 FPS*') 'The chart says something else.'; Shot 'Games-Statistics'
    }
    Step 'Two measurements are compared, before and after' {
        Open-GameTab 'Analysis'; Wait-TextOf 'PairVerdict' 'No clear difference*'   # 142 and 148 FPS
        $box = Get-Id 'OtherRun'; Expand-Element $box; $first = Wait-For { $r = @(Get-All 'ListItem' $box); if ($r.Count -ge 6) { $r[-1] } } 'the choices'; Select-Element $first; Collapse-Element $box
        Wait-TextOf 'PairVerdict' 'The second one ran better*'; Wait-TextOf 'PairChanged' '*Turn on Game Mode*'; Wait-Text '+25.4 %*better'; Assert (-not (Find-Id 'PairDoubts')) 'It doubts equal conditions.'
    }
    Step 'Measurements are saved as CSV' {
        Invoke-Element (Get-Id 'ExportRuns'); Wait-Text 'Recordings written as CSV'; $files = @(Get-ChildItem (Join-Path $script:Data 'Files') -Filter 'frames-*.csv'); Assert ($files.Count -eq 2) "$($files.Count) files."
        $table = Import-Csv ($files | Where-Object Name -NotLike '*timeline*').FullName; Assert ($table.Count -eq 6 -and $table[0].average_fps -eq '118' -and $table[5].enough_samples -eq 'yes') 'The table is wrong.'
        Assert (@(Import-Csv ($files | Where-Object Name -Like '*timeline*').FullName).Count -eq 300) 'The timeline is wrong.'
    }
    Step 'Details explain a game with what was measured' {
        Open-Page 'Games'; Open-Dialog { Find-Name "About $gameName" 'Button' }; Wait-Text 'Processor and graphics card are in balance'; Wait-Text 'What suits it on this PC'; Shot 'Games-About'; Click-Dialog 'CloseButton'
    }
    Step 'A session with a power plan of its own shows that, and goes back' {
        Open-Dialog { Find-Name "Set up gaming profile for $gameName" 'Button' }; $name = Select-OtherPlan
        $quiet = @(Get-All 'CheckBox' (Get-Id 'Dialog')) | Where-Object { $_.Cached.Name -notlike '* *' } | Select-Object -First 1; if ($quiet) { Switch-Element $quiet }
        Shot 'Games-Settings'; Click-Dialog 'PrimaryButton'; [void](Wait-For { (Get-Setting 'GameSessions').'added-0123456789'.Plan } 'the plan to be saved' 5)
        Open-Dialog { Find-Name "* profile: $gameName" 'Button' }; $texts = Get-Texts; Shot 'Games-Session-Plan'
        Assert ([bool]($texts -like "*$name")) "The review does not name the plan $name."; if ($quiet) { Assert ($texts -contains 'Efficiency mode for programs in the background') 'The review does not name the held back program.' }
        if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' }
        Wait-Text 'The settings are on. Start the game now.*'; Invoke-Element (Get-Id 'EndSession'); Wait-Text 'The session ended'; Wait-Text 'Your own settings are back.'
    }
    Step 'The program of a game can be chosen from its folder' {
        # Only on a PC with a game whose program is in doubt
        $texts = Get-Texts; $at = 1..($texts.Count - 1) | Where-Object { $texts[$_] -like 'Its program is not known yet*' } | Select-Object -First 1; if (-not $at) { return }
        $name = $texts[$at - 1]; Open-Dialog (Open-Menu "Choose the program of $name" $name); Wait-Text "Which program is $name*"; Shot 'Games-Program'
        Click-Dialog 'PrimaryButton'; [void](Wait-For { @((Get-Setting 'GamePrograms').PSObject.Properties).Count -gt 0 } 'the choice to be saved')
    }
    Step 'Measurements can be forgotten' {
        Open-Page 'Benchmark'; Open-GameTab 'Recordings'; Open-Dialog (Wait-For { Find-Id 'ForgetRuns' } 'the button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Nothing is measured yet.*'; Assert (-not (Find-Id 'Runs')) 'The list is still there.'
    }
    }
    if ($Part -eq 'Files') {
    function Go([string]$Path) { Set-Text (Wait-For { Find-Id 'RegPath' } 'RegPath') $Path; Invoke-Element (Get-Id 'RegGo'); Wait-Path $Path }
    function Wait-Path([string]$Path) { [void](Wait-For { (Get-Value (Get-Id 'RegPath')) -eq $Path -and (Get-TextOf 'RegNote') -match 'key|value' } "the key $Path") }
    function Get-More([string]$Id) { Invoke-Element (Get-Id 'MoreButton'); Wait-For { Find-Id $Id } $Id }
    function New-Key([string]$Name) { Open-Dialog (Get-Id 'RegNewKey'); Set-Text (Wait-For { Find-Id 'RegKeyName' } 'RegKeyName') $Name; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Name 'Make this key?' } 'the review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Made 1 change' }
    $key = "HKCU\Software\RemedyOsFiles$PID"
    Step 'Registry: a bookmark brings the key back, and Up goes one key up' {
        Open-Page 'Registry'; Go 'HKCU\Control Panel\Desktop'; Expand-Element (Get-Id 'RegBookmarks'); Invoke-Element (Wait-For { Find-Name 'Add this key' 'MenuItem' } 'Add this key')
        [void](Wait-For { "$(Get-Setting 'RegistryBookmarks')" -eq 'HKCU\Control Panel\Desktop' } 'the bookmark to be saved'); Invoke-Element (Get-Id 'RegUp'); Wait-Path 'HKCU\Control Panel'
        Expand-Element (Get-Id 'RegBookmarks'); Invoke-Element (Wait-For { Find-Name 'HKCU\Control Panel\Desktop' 'MenuItem' } 'the bookmark'); Wait-Path 'HKCU\Control Panel\Desktop'
        Expand-Element (Get-Id 'RegBookmarks'); Invoke-Element (Wait-For { Find-Name 'Remove this key' 'MenuItem' } 'Remove this key'); [void](Wait-For { -not (Get-Setting 'RegistryBookmarks') } 'the bookmark to go away')
    }
    Step 'Registry: a file is reviewed and imported, and the key exported again' {
        Go 'HKCU\Software'; New-Key "RemedyOsFiles$PID"; Go $key; $file = Join-Path $script:Data 'values.reg'
        @('Windows Registry Editor Version 5.00', '', "[HKEY_CURRENT_USER\Software\RemedyOsFiles$PID]", '"One"="first"', '"Two"=dword:00000010') | Set-Content $file -Encoding Unicode
        Invoke-Element (Get-More 'RegImport'); Select-File $file; [void](Wait-For { Find-Id 'Dialog' } 'the review'); Shot 'Registry-Import'; Click-Dialog 'PrimaryButton'; Wait-Text 'Made 2 changes'
        [void](Wait-For { (Find-Name 'One, *' 'ListItem') -and (Find-Name 'Two, *' 'ListItem') } 'both values')
        Invoke-Element (Get-More 'RegExport'); Wait-Text '2 values exported'; $text = Get-Content (Get-ChildItem (Join-Path $script:Data 'Files') -Filter *.reg | Select-Object -First 1).FullName -Raw
        Assert ($text -like '*"One"="first"*' -and $text -like '*"Two"=dword:00000010*') 'The exported file is wrong.'
    }
    Step 'Registry: files that are broken or touch protected settings are refused' {
        $file = Join-Path $script:Data 'broken.reg'; 'This is no registry file' | Set-Content $file; Invoke-Element (Get-More 'RegImport'); Select-File $file; Wait-Text 'Nothing to import'
        $file = Join-Path $script:Data 'defender.reg'; @('Windows Registry Editor Version 5.00', '', '[HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender]', '"DisableAntiSpyware"=dword:00000001') | Set-Content $file -Encoding Unicode
        Invoke-Element (Get-More 'RegImport'); Select-File $file; Wait-Text '*Defender*'; if (Find-Id 'Dialog') { Shot 'Registry-Refused'; Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'A Defender setting could be imported.'; Click-Dialog 'CloseButton' }
    }
    Step 'Registry: only empty keys can be deleted, and undoing a new key leaves it' {
        Go $key; Invoke-Element (Get-More 'RegDeleteKey'); Wait-Text 'This key is not empty'; New-Key 'Inner'; Go "$key\Inner"
        Open-Dialog (Get-More 'RegDeleteKey'); Click-Dialog 'PrimaryButton'; Wait-Path $key; Wait-Text 'Made 1 change'; Assert (-not (Find-Name 'Inner' 'ListItem')) 'The key is still listed.'
        New-Key 'Again'; Go "$key\Again"; Open-Dialog (Get-Id 'RegUndo'); Click-Dialog 'PrimaryButton'; Wait-Path $key; Assert (-not (Find-Name 'There is no such key')) 'It complains about the key that it just removed.'
        Invoke-Element (Get-More 'RegReload'); Start-Sleep -Milliseconds 500; Wait-Path $key
    }
    }
    if ($Part -eq 'Overview') {
    Step 'PC health looks at this PC, puts first what needs a look, and gives no score' {
        Open-Page 'Health'; Wait-TextOf 'HealthSummary' '*Looked at *' 40; Shot 'Health'
        # What is fine is folded, a line for each part
        foreach ($fold in @(Get-All 'Button' | Where-Object { $_.Cached.Name -match 'fine' })) { Expand-Element $fold }; Start-Sleep 1; Move-Page 100; Shot 'Health-All'; $texts = Get-Texts
        foreach ($name in 'Antivirus', 'Windows Update', 'Secure Boot', 'Free space', 'Saved originals') { Assert ($texts -contains $name) "$name is missing." }
        Assert (-not ($texts -match 'score of|/ ?100')) 'There is a score.'
        Invoke-Element (Get-Id 'HealthReload'); Start-Sleep -Milliseconds 300; Wait-TextOf 'HealthSummary' '*Looked at *' 40
    }
    Step 'Home names what is open and opens the page' {
        Open-Page 'Dashboard'; $card = Wait-For { foreach ($id in 'PendingHealth', 'OpenAlert') { if ($c = Find-Id $id) { return $c } } } 'a finding'; Shot 'Home-Health'; Invoke-Element $card; Wait-TextOf 'HealthSummary' '*Looked at *' 40
    }
    Step 'Recommendations say why, and can be hidden and shown again' {
        Open-Page 'Recommendations'; Wait-Text 'Because: *'; Shot 'Recommendations'; $hide = Wait-For { if ($h = Find-Name 'Hide: *' 'Hyperlink') { $h } else { Find-Name 'Hide: *' 'Button' } } 'something to hide'
        $title = $hide.Cached.Name.Substring(6); Invoke-Element $hide; [void](Wait-For { (Get-Texts) -notcontains $title } "'$title' to go away"); Assert (@(Get-Setting 'HiddenAdvice').Count -eq 1) 'It was not saved.'
        Invoke-Element (Wait-For { Find-Id 'ShowHidden' } 'the link to the hidden ones'); [void](Wait-For { (Get-Texts) -contains $title } 'the hidden one')
        Invoke-Element (Wait-For { foreach ($type in 'Hyperlink', 'Button') { if ($e = Find-Name "Show again: $title" $type) { return $e } } } 'Show again'); [void](Wait-For { -not (Find-Id 'ShowHidden') } 'the link to go away'); Wait-Text $title
    }
    Step 'A recommendation with tweaks opens the review' {
        $review = Find-Optional 'Review * tweak*' 'Button'
        if ($review) { Open-Dialog $review; Wait-Text 'Highest risk: *'; Shot 'Recommendations-Review'; Click-Dialog 'CloseButton'; Assert (-not (Find-Name 'Something went wrong')) 'An error was shown.' } else { '        Not tried here: on this PC there was nothing to choose.' }
    }
    }
    if ($Part -eq 'Tweaks') {
    function Find-Tweak([string]$Text) { Set-Text (Wait-For { Find-Id 'TweakSearch' } 'TweakSearch') $Text; Start-Sleep -Milliseconds 500 }
    function Choose-Filter([string]$Name) { $box = Get-Id 'TweakFilter'; Expand-Element $box; Select-Element (Wait-For { Find-Name $Name 'ListItem' } $Name); Start-Sleep -Milliseconds 500 }
    Step 'Tweak Explorer: search, details, filters' {
        Open-Page 'Tweaks'; Wait-TextOf 'TweakCount' '* tweaks'; Shot 'Tweaks'
        Find-Tweak 'long paths'; Wait-TextOf 'TweakCount' '1 of *'; Expand-Element (Wait-For { Find-Name '*long*' 'Button' } 'the tweak'); Wait-Text 'Documented by the maker*'; Wait-Text 'Disadvantages'; Wait-Text '*LongPathsEnabled*'; Shot 'Tweaks-Details'
        Find-Tweak 'qqqq'; Wait-TextOf 'TweakCount' '0 of *'; Find-Tweak ''
        Choose-Filter 'The benefit depends*'; Wait-TextOf 'TweakCount' '* of *'; Choose-Filter 'Everything*'; Wait-TextOf 'TweakCount' '* tweaks'
    }
    Step 'Personalization: a tweak shows its disadvantage in the review, is applied and restored' {
        Open-Page 'Personalization'; Find-Tweak 'transparency'; $was = Get-TextOf 'TweakCount'; Shot 'Personalization'
        $box = Find-Optional 'Select *' 'CheckBox'
        if ($box) {
            Switch-Element $box; Open-Dialog (Wait-For { if (Test-Button 'Review') { Find-Id 'Review' } } 'the review button'); Wait-Text 'Disadvantage: Windows looks plainer.'; Click-Dialog 'PrimaryButton'; Wait-Text 'Applied 1 change'
            Expand-Element (Get-Named '*transparency*' 'Button'); Open-Dialog (Wait-For { Find-Name 'Restore *' 'Button' } 'Restore'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
        } else { '        Not tried here: on this PC there was nothing to choose.' }
    }
    Step 'Windows AI: every tweak says what it costs, and the other places are reachable' {
        Open-Page 'WindowsAi'; Wait-Text 'Copilot is an app now*'; Wait-TextOf 'TweakCount' '* tweaks'; Shot 'WindowsAi'; Invoke-Element (Get-Id 'OpenApps'); [void](Wait-For { Find-Id 'TabApps' } 'the page with the apps')
    }
    Step 'What is deleted for good has to be accepted' {
        Open-Page 'WindowsAi'; $box = Find-Optional 'Select *Recall*' 'CheckBox'
        if ($box) { Switch-Element $box; Open-Dialog (Wait-For { if (Test-Button 'Review') { Find-Id 'Review' } } 'the review button'); Wait-Text 'Cannot be undone: *'; $dialog = Get-Id 'Dialog'; Assert (-not (Get-Id 'PrimaryButton' $dialog).Current.IsEnabled) 'It could be applied without accepting.'; Shot 'WindowsAi-Review'; Click-Dialog 'CloseButton'; Switch-Element (Get-Named 'Select *Recall*' 'CheckBox') } else { '        Not tried here: on this PC there was nothing to choose.' }
    }
    Step 'Privacy: choose, review, apply' {
        Open-Page 'Privacy'; $box = Find-Optional 'Select *' 'CheckBox'
        if ($box) { Switch-Element $box; Open-Dialog (Wait-For { if (Test-Button 'Review') { Find-Id 'Review' } } 'the review button'); if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' }; Wait-Text 'Applied 1 change'; Choose-Filter 'Set by RemedyOS'; Wait-Text 'Applied by RemedyOS' } else { '        Not tried here: on this PC there was nothing to choose.' }
        Shot 'Privacy'; Wait-Text 'App permissions'; [void](Get-Sure { Find-Name 'Open the settings for Camera' 'Button' } 'the way to the camera settings'); Move-Page 100; Shot 'Privacy-Permissions'
    }
    }
    if ($Part -eq 'Detector') {
    Step 'A scan finds the bad values that were put into the sandbox' {
        Open-Page 'Detector'; Wait-TextOf 'ScanSummary' 'Not looked yet.'; Assert (-not (Find-Id 'AllowCorrections')) 'Corrections are offered before anything was found.'
        Invoke-Element (Get-Id 'Scan'); Wait-TextOf 'ScanSummary' '* finding*' 60; Shot 'Detector'
        foreach ($title in 'SystemResponsiveness is set to a value Windows does not accept', 'TCP values from old Windows versions are set', 'Windows no longer restarts a graphics driver that hangs') { [void](Wait-For { Find-Name $title 'Button' } $title) }
    }
    Step 'Only looking is the default, and a finding explains itself' {
        Assert (-not (Find-Name 'Correct: *' 'CheckBox')) 'There is a box although corrections are not allowed.'; Assert (-not (Find-Id 'ReviewCorrections')) 'There is a review button.'
        Expand-Element (Get-Named 'SystemResponsiveness is set*' 'Button'); Wait-Text 'Why it matters'; Wait-Text 'Side effects'; Wait-Text 'Way back'; Wait-Text 'SystemResponsiveness is 0*'; [void](Wait-For { Find-Name 'Documentation' 'Hyperlink' } 'the link'); Shot 'Detector-Finding'
    }
    Step 'Allowed, chosen, reviewed: the finding goes away, and the original is saved' {
        Switch-Element (Get-Id 'AllowCorrections'); $box = Wait-For { Find-Name 'Correct: SystemResponsiveness*' 'CheckBox' } 'the box'; Assert (-not (Test-Button 'ReviewCorrections')) 'Nothing is chosen, but the button works.'
        Switch-Element $box; Switch-Element (Get-Named 'Correct: TCP values*' 'CheckBox'); Wait-TextOf 'ReviewCorrections' 'Review 2 corrections'; Shot 'Detector-Allowed'
        Open-Dialog (Get-Id 'ReviewCorrections'); Wait-Text 'Correct 2 findings?'; Shot 'Detector-Review'; Click-Dialog 'PrimaryButton'
        [void](Wait-For { -not (Find-Name 'SystemResponsiveness is set*' 'Button') -and -not (Find-Name 'TCP values from old*' 'Button') } 'the corrected findings to go away' 60); [void](Wait-For { Find-Name 'Windows no longer restarts*' 'Button' } 'the finding that was not chosen')
        Open-Page 'Recovery'; Wait-Text 'SystemResponsiveness'; Shot 'Detector-Recovery'
    }
    Step 'Put back, it is found again' {
        $row = Get-Named 'Restore *SystemResponsiveness*' 'Button'; Open-Dialog $row; Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
        Open-Page 'Detector'; Invoke-Element (Get-Id 'Scan'); [void](Wait-For { Find-Name 'SystemResponsiveness is set*' 'Button' } 'the finding again' 60)
    }
    }
    if ($Part -eq 'Lab') {
    Step 'Two invented snapshots are compared: better, worse, and only chance' {
        Open-Page 'Benchmark'; Wait-TextOf 'CompareVerdict' '1 better, 1 worse, 2 without a real difference.'; Wait-Text '20.0 % better'; Wait-Text 'Something got worse'; Wait-TextOf 'CompareWarnings' 'Another power plan: Balanced, then Tuned.*'
        Assert ((Get-All 'ListItem' (Get-Id 'Changes')).Count -eq 4) 'Not every value is listed.'; Move-Page 60; Shot 'Lab-Compare'
    }
    Step 'A value shows how it went in all snapshots' {
        Select-Element (Get-Named '*1% low*' 'ListItem'); [void](Wait-For { Find-Id 'Trend' } 'the chart'); Wait-Text '*1% low, in all snapshots'; Move-Page 100; Shot 'Lab-Trend'
    }
    Step 'The other way round the verdict turns around' {
        foreach ($pair in @('CompareFirst', 'Third*'), @('CompareSecond', 'Middle*')) { $box = Get-Id $pair[0]; Expand-Element $box; Select-Element (Wait-For { Get-All 'ListItem' $box | Where-Object { $_.Cached.Name -like $pair[1] } | Select-Object -First 1 } $pair[1]); Start-Sleep -Milliseconds 400 }
        Wait-Text '16.7 % worse'
    }
    Step 'A new snapshot: name, rounds, stop, and the real thing' {
        Move-Page 0; foreach ($id in 'Pacing', 'Cpu', 'Memory', 'Gpu', 'Network', 'Idle') { Switch-Element (Get-Id "Include$id") }; $box = Get-Id 'Rounds'; Expand-Element $box; Select-Element (Wait-For { Find-Name '1 round*' 'ListItem' } 'one round')
        Wait-TextOf 'SnapshotDuration' 'Takes about 10 seconds*'; Open-Dialog (Get-Id 'TakeBenchmark'); Set-Text (Wait-For { Find-Id 'NewName' } 'the name') ''; Wait-Text 'Give it a name.'; Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'An empty name was accepted.'
        Set-Text (Wait-For { Find-Id 'NewName' } 'NewName') 'Real one'; Click-Dialog 'PrimaryButton'; Invoke-Element (Wait-For { Find-Id 'BenchStop' } 'Stop' 15); Wait-Text 'Cancelled'
        [void](Wait-For { (Find-Id 'TakeBenchmark').Current.IsEnabled } 'the button'); Open-Dialog (Get-Id 'TakeBenchmark'); Set-Text (Wait-For { Find-Id 'NewName' } 'the name') 'Real one'; Click-Dialog 'PrimaryButton'; Wait-Text 'Snapshot "Real one" saved' 60; Shot 'Lab-New'
        $saved = @(Get-Content (Join-Path $script:Data 'snapshots.json') -Raw | ConvertFrom-Json | ForEach-Object { $_ }); Assert ($saved.Count -eq 4 -and $saved[-1].Name -eq 'Real one' -and $saved[-1].Values[0].Id -eq 'start') 'The snapshot was not saved.'
    }
    Step 'Export and delete' {
        Invoke-Element (Get-Id 'ExportBenchmarks'); Wait-Text 'Measurements written as JSON and CSV'; $csv = @(Get-ChildItem (Join-Path $script:Data 'Files') -Filter 'benchmarks-*.csv'); Assert ($csv.Count -eq 1 -and (Import-Csv $csv[0].FullName).Count -eq 13) 'The CSV file is not right.'
        Open-Dialog (Get-Id 'RemoveSnapshot'); Wait-Text 'Delete the snapshot "Real one"?'; Click-Dialog 'PrimaryButton'; [void](Wait-For { @(Get-Content (Join-Path $script:Data 'snapshots.json') -Raw | ConvertFrom-Json | ForEach-Object { $_ }).Count -eq 3 } 'the snapshot to go away')
    }
    }
    if ($Part -eq 'Diagnostics') {
    Step 'What Windows recorded is read, and nothing is invented' {
        Open-Page 'Diagnostics'; Wait-For { (Get-TextOf 'DiagnosticsSummary') -notlike 'Reading*' } 'the log' 40 | Out-Null; [void](Wait-For { -not (Find-Name 'Reading' 'ProgressBar') } 'the end of reading' 40)
        Assert ((Get-TextOf 'DiagnosticsSummary') -match 'last 30 days|does not let|is disabled on this PC') "The summary says: $(Get-TextOf 'DiagnosticsSummary')"; Assert ((Get-TextOf 'StartTimesText') -match 'desktop after|has not recorded|administrator') 'No start times.'
        foreach ($id in 'SlowText', 'HeldUpText', 'CrashFilesText') { Assert ((Get-TextOf $id).Length -gt 0) "$id is empty." }; Shot 'Diagnostics'; Move-Page 100; Shot 'Diagnostics-End'; Move-Page 0
    }
    Step 'The list can be filtered' {
        $box = Find-Id 'ProblemFilter'
        if ($box) { Expand-Element $box; $kind = Wait-For { Get-All 'ListItem' $box | Where-Object { $_.Cached.Name -match '\((\d+)\)$' -and $_.Cached.Name -notlike 'Everything*' } | Select-Object -First 1 } 'a kind'; [void]($kind.Cached.Name -match '\((\d+)\)$'); $count = [int]$Matches[1]; Select-Element $kind
            [void](Wait-For { $list = Find-Id 'Problems'; if ($list) { $n = @(Get-All 'ListItem' $list).Count; $n -gt 0 -and $n -le $count } } 'the shorter list'); Shot 'Diagnostics-Filter' }
    }
    Step 'The report is written, and names neither the account nor the PC' {
        Invoke-Element (Get-Id 'SaveReport'); Wait-Text 'Report written. Nothing was sent' 60; $file = @(Get-ChildItem (Join-Path $script:Data 'Files') -Filter 'report-*.txt'); Assert ($file.Count -eq 1) 'No report.'
        $text = Get-Content $file[0].FullName -Raw; foreach ($part in 'This PC', 'PC health', 'Problems of the last 30 days', 'Bad Tweak Detector', 'Set by RemedyOS') { Assert ($text.Contains($part)) "The report has no part '$part'." }
        Assert (-not $text.Contains($env:USERPROFILE)) 'The report has the folder of the account.'; Assert ($text -notmatch "\b$([regex]::Escape($env:USERNAME))\b") 'The report has the name of the account.'; Assert ($text -cnotmatch "\b$([regex]::Escape($env:COMPUTERNAME))\b") 'The report has the name of the PC.'
    }
    }
    if ($Part -eq 'Profiles') {
    # The menu has an entry Gaming as well, so only the list counts
    function Find-Profile([string]$Like) { if ($list = Find-Id 'ProfileList') { Get-All 'ListItem' $list | Where-Object { $_.Cached.Name -like $Like } | Select-Object -First 1 } }
    function Pick([string]$Like) { Select-Element (Wait-For { Find-Profile $Like } "the profile $Like"); Start-Sleep -Milliseconds 300 }
    function Save-Name([string]$Text) { Set-Text (Wait-For { Find-Id 'NewProfileName' } 'the box for the name') $Text; Start-Sleep -Milliseconds 200 }
    Step 'Profile Manager lists the profiles, and those of RemedyOS cannot be changed' {
        Open-Page 'Profiles'; [void](Wait-For { Find-Profile 'Balanced' } 'Balanced'); Pick 'Gaming'; Wait-TextOf 'ProfileName' 'Gaming'; Assert (-not (Find-Id 'DeleteProfile')) 'Gaming could be deleted.'; Shot 'Profiles'
    }
    Step 'Duplicate, with a name that is taken and one that is free' {
        Open-Dialog (Get-Id 'DuplicateProfile'); Save-Name 'Balanced'; Wait-Text 'RemedyOS has a profile with this name.'; Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'A taken name was accepted.'
        Save-Name 'Evening'; Click-Dialog 'PrimaryButton'; Wait-Text 'Profile "Evening" saved'; Wait-TextOf 'ProfileName' 'Evening'
    }
    Step 'Edit and compare' {
        Open-Dialog (Get-Id 'EditProfile'); $box = Wait-For { Find-Name 'Dark mode*' 'CheckBox' } 'dark mode'; Switch-Element $box; Shot 'Profiles-Edit'; Click-Dialog 'PrimaryButton'; Wait-Text 'Profile "Evening" saved'
        $other = Get-Id 'CompareWith'; Expand-Element $other; Select-Element (Wait-For { $found = @(Get-All 'ListItem' | Where-Object { $_.Cached.Name -eq 'Gaming' -and $_.Current.AutomationId -notmatch '^(Nav|Go)' }); if ($found.Count -gt 1) { $found[-1] } } 'Gaming in the box'); Wait-Text 'Only in Evening'; Wait-Text 'Only in Gaming'; Shot 'Profiles-Compare'
    }
    Step 'Export, import, rename, delete' {
        Invoke-Element (Get-Id 'ExportProfile'); Wait-Text 'Profile with * saved'; $file = @(Get-ChildItem (Join-Path $script:Data 'Files') -Filter *profile*.json); Assert ($file.Count -eq 1) 'No profile file.'
        Invoke-Element (Get-Id 'ImportProfile'); Select-File $file[0].FullName; Wait-Text 'Profile added. Nothing has changed yet'; Wait-TextOf 'ProfileName' 'Evening 2'
        Open-Dialog (Get-Id 'RenameProfile'); Save-Name 'Night'; Click-Dialog 'PrimaryButton'; Wait-TextOf 'ProfileName' 'Night'
        Open-Dialog (Get-Id 'DeleteProfile'); Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Find-Profile 'Night') } 'the profile to go away')
    }
    Step 'A file with unknown tweaks is taken over without them, and other files are refused' {
        $file = Join-Path $script:Data 'my-profile.json'; @{ Schema = 1; Name = 'Mine'; Tweaks = @('game-mode', 'not-a-tweak'); GameProfiles = @{} } | ConvertTo-Json | Set-Content $file
        Invoke-Element (Get-Id 'ImportProfile'); Select-File $file; Wait-Text '*1 are unknown to this version*'; Wait-TextOf 'ProfileName' 'Mine'
        'no profile' | Set-Content $file; Invoke-Element (Get-Id 'ImportProfile'); Select-File $file; Wait-Text '*not a*profile*'
    }
    Step 'A profile opens on Everyday settings, where the choice can be saved again' {
        Pick 'Evening'; Invoke-Element (Get-Id 'OpenProfile'); Wait-Text 'Your profile "Evening".'; Shot 'Optimize-Own'
        Open-Dialog (Get-Id 'SaveProfile'); Save-Name 'Copy of my evening'; Click-Dialog 'PrimaryButton'; Wait-Text 'Profile "Copy of my evening" saved'; Open-Page 'Profiles'; [void](Wait-For { Find-Profile 'Copy of my evening' } 'the new profile')
    }
    }
    if ($Part -like 'FirstPage*') {
    Step 'Every third page also works as the page RemedyOS starts with' {
        [void](Wait-For { Find-Id 'NextStep' } 'Home'); $file = Join-Path $script:Data 'settings.json'
        # What is only there after reading
        $signs = [ordered]@{ Health = '*Looked at *'; Firmware = 'Smart App Control'; PcDetails = "*$((Get-CimInstance Win32_ComputerSystem).Model)*"; Telemetry = { (Get-TextOf 'DiagnosticLevel') -match 'data|Off|does not say' }; Power = '* settings, * more that Windows hides' }
        $pages = @(Get-PageIds | Where-Object { $_ -ne 'Registry' }); $mine = @([int]$Part.Substring(9) - 1; 1..12 | ForEach-Object { [int]$Part.Substring(9) - 1 + 3 * $_ }) | Where-Object { $_ -lt $pages.Count } | ForEach-Object { $pages[$_] }
        foreach ($page in $mine) {
            Stop-App; $settings = if (Test-Path $file) { Get-Content $file -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
            $settings | Add-Member StartPage $page -Force; $settings | ConvertTo-Json -Depth 20 | Set-Content $file -Encoding utf8
            Start-App (Resolve-Path $Exe).Path; [void](Wait-For { $n = Find-Id "Nav$page"; $n -and $n.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected } "$page as the first page")
            if ($signs[$page]) { [void](Wait-For { if ($signs[$page] -is [scriptblock]) { & $signs[$page] } else { @(Get-Texts) -like $signs[$page] } } "$page to show '$($signs[$page])'" 60) }; Start-Sleep -Milliseconds 900
            [void](Wait-For { -not (Find-Name 'Reading*' 'ProgressBar') } "$page to finish reading" 60); Start-Sleep -Milliseconds 700
            Assert (-not (Find-Name 'Something went wrong')) "$page shows an error: $((Get-Texts) -join ' | ')"; Assert (-not (Find-Name 'Could not *')) "$page could not do something: $((Get-Texts) -join ' | ')"
        }
    }
    }
    if ($Part -eq 'Options') {
    Step 'Processor page: Windows decides about the page file, and the buttons work' {
        Open-Page 'Processor'; Wait-Text 'Slowest processor state'; Invoke-Element (Get-Id 'MeasurePrograms')
        if (-not (Test-Button 'PageFileAuto')) { Open-Dialog (Get-Id 'PageFileFixed'); Click-Dialog 'PrimaryButton'; Approve-Risk; Wait-TextOf 'PageFileState' '*8*192*' }
        Open-Dialog (Wait-For { if (Test-Button 'PageFileAuto') { Find-Id 'PageFileAuto' } } 'Let Windows decide'); Click-Dialog 'PrimaryButton'; Wait-Text '* 1 change'; [void](Wait-For { -not (Test-Button 'PageFileAuto') } 'the page to show it')
        Invoke-Element (Get-Id 'PowerOptimize'); Wait-TextOf 'ProfileText' 'Balanced: Safe everyday settings.*'
    }
    Step 'Recovery: going back to a snapshot takes back a change made since' {
        Open-Page 'Recovery'; Invoke-Element (Wait-For { Find-Id 'TakeSnapshot' } 'the button'); Wait-Text 'Snapshot of * states saved' 40
        Open-List 'Services' 'Services'; Search-List 'Spooler'; Select-Row '*pooler*'; Open-Dialog (Get-Id 'ListManual'); Click-Dialog 'PrimaryButton'; Wait-Text 'Made 1 change'
        Invoke-Element (Get-Id 'ListReload'); Wait-List; [void](Get-Row '*pooler*Manual*')
        Open-Page 'Recovery'; $box = Wait-For { Find-Id 'Snapshots' } 'the list of snapshots'; Expand-Element $box; Select-Element (Wait-For { Find-Name 'RemedyOs-snapshot-*' 'ListItem' } 'the snapshot'); Start-Sleep -Milliseconds 400
        Invoke-Element (Get-Id 'CompareSnapshot'); [void](Wait-For { Find-Name 'Go back to *1 state differs' } 'the review' 40); Shot 'Recovery-GoBack'
        if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' }; Wait-Text 'Made 1 change'
        Invoke-Element (Get-Id 'CompareSnapshot'); Wait-Text 'Nothing changed since the snapshot' 40; Invoke-Element (Get-Id 'CheckBackups'); Wait-TextOf 'CheckText' '*'
    }
    Step 'Settings are kept: RemedyOS starts with the chosen page' {
        Open-Page 'Settings'
        $page = Get-Id 'StartPage'; Expand-Element $page; Select-Element (Wait-For { Find-InBox 'PC health' } 'PC health'); [void](Wait-For { (Get-Setting 'StartPage') -eq 'Health' } 'the page to be saved')
        Stop-App; Start-App (Resolve-Path $Exe).Path; Wait-TextOf 'HealthSummary' '*Looked at *' 40
    }
    }
    if ($Part -like 'Cleanup*' -or $Part -like 'Reach*' -or $Part -in 'Telemetry', 'Look', 'Keys', 'Mouse') {
    $tips = 'Plan-setting.no-lock-screen-tips'; $messages = 'Plan-setting.no-explorer-ads'
    function Get-Selected { if ((Get-TextOf 'FooterText') -match '^(\d+) change') { [int]$Matches[1] } else { 0 } }
    function Test-On([string]$Id) { (Wait-For { Find-Id $Id } $Id).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On' }
    function Test-Chosen([string]$Id) { (Get-Id $Id).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected }
    function Search-Plan([string]$Words) { Set-Text (Wait-For { Find-Id 'PlanSearch' } 'the search') $Words; Start-Sleep -Milliseconds 600 }
    function Open-Goals { Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenCleanup' } 'the shortcut'); [void](Wait-For { ($b = Find-Id 'MainStep') -and $b.Current.IsEnabled -and (Find-Id 'PresetBalanced') } 'the goals' 90) }
    function Next-Step([string]$Text) { [void](Wait-For { ($b = Find-Id 'MainStep') -and $b.Current.IsEnabled -and $b.Current.Name -like $Text } "the button '$Text'"); Invoke-Element (Get-Id 'MainStep') }
    # RemedyOS writes down everything it does. As long as there is nothing, nothing was done
    function Assert-Untouched { Open-Page 'Dashboard'; Wait-Text 'RemedyOS has not changed anything yet.*' }
    }
    if ($Part -eq 'Cleanup') {
    Step 'A new user finds the scan at once, and it changes nothing' {
        Wait-TextOf 'NextTitle' 'What would you like to improve?'; Assert ((Get-Id 'NextStep').Current.Name -eq 'Scan my PC') 'The first button is not the scan.'; Shot '1-Home-First'
        Invoke-Element (Get-Id 'NextStep'); Wait-TextOf 'NextTitle' $scanned 90; Shot '2-Home-Suggestions'; Wait-Text 'RemedyOS has not changed anything yet.*'
    }
    if ($isServer) {
    Step 'A Windows without reviewed rules is told so, and nothing can be selected' {
        Invoke-Element (Get-Id 'NextStep'); [void](Wait-For { Find-Id 'PlanHeading' } 'what was found'); Wait-Text 'This Windows was not checked'; Wait-Text '*Windows Server*'; Wait-TextOf 'FooterText' 'No changes selected'; Shot '5-Review'
        Assert (-not (Get-All 'CheckBox' | Where-Object { $_.Cached.AutomationId -like 'Plan-*' -and $_.Current.IsEnabled })) 'Something can be ticked.'; Assert-Untouched
    }
    } else {
    Step 'The goal and what is used are asked first, and everything that is used is kept' {
        Open-Goals; Select-Element (Get-Id 'PresetBalanced'); Start-Sleep -Milliseconds 500; Shot '3-Goal'; Next-Step 'Choose what to keep'
        foreach ($id in 'KeepGamePass', 'KeepBluetooth') { Assert (Test-On $id) "$id is not kept by itself." }; Shot '4-Keep'; Next-Step 'Review * change*'
        Wait-TextOf 'PlanHeading' 'Balanced*proposed change*'; Wait-TextOf 'PlanSummary' '*'; Assert ((Get-Selected) -gt 1) 'There is nothing to review.'; Shot '5-Review'
        # What the kept things need can be read, and not be ticked
        Search-Plan 'xbox'; Assert (-not (Find-Name 'Select for removal: *Xbox*' 'CheckBox')) 'Game Pass is kept, and a part of it can still be removed.'; Search-Plan ''
    }
    Step 'A suggestion is turned down, and Undo and Redo of a choice work' {
        $all = Get-Selected; Search-Plan 'messages from OneDrive'; Assert (Test-On $messages) 'It was not selected.'; Switch-Element (Get-Id $messages); [void](Wait-For { (Get-Selected) -eq $all - 1 } 'one less')
        Invoke-Element (Get-Id 'UndoChoice'); [void](Wait-For { (Get-Selected) -eq $all } 'the choice to come back'); Invoke-Element (Get-Id 'RedoChoice'); [void](Wait-For { (Get-Selected) -eq $all - 1 } 'one less again'); Search-Plan ''
    }
    Step 'The choices stay on other pages and in the advanced view' {
        $all = Get-Selected; Open-Page 'Apps'; Open-Page 'Cleanup'; [void](Wait-For { (Get-Selected) -eq $all } 'the same number'); Switch-Element (Get-Id 'AdvancedView'); [void](Wait-For { Get-Setting 'AdvancedMode' } 'the advanced view'); Start-Sleep 1; Shot '6-Review-Advanced'
        $columns = @(Get-All 'Text' | Where-Object { $_.Cached.Name -in 'Affects', 'Only you', 'Everybody on this PC' -and -not $_.Current.IsOffscreen } | ForEach-Object { [int]$_.Current.BoundingRectangle.Left } | Sort-Object -Unique); Assert ($columns.Count -and $columns[-1] - $columns[0] -le 2) "The columns of the table are not below each other: $($columns -join ', ')"
        Assert ((Get-Selected) -eq $all) 'The other view selected something else.'; Search-Plan 'messages from OneDrive'; Assert (-not (Test-On $messages)) 'The other view forgot a choice.'; Search-Plan ''
        Switch-Element (Get-Id 'AdvancedView'); [void](Wait-For { -not (Get-Setting 'AdvancedMode') } 'the guided view'); Start-Sleep 1; Assert ((Get-Selected) -eq $all) 'Going back selected something else.'
    }
    Step 'A canceled review changes nothing, and the plan waits on Home' {
        Open-Dialog (Get-Id 'MainStep'); Shot '7-Approve'; Click-Dialog 'CloseButton'; Assert-Untouched; Wait-TextOf 'NextTitle' 'You have a plan that is not finished'; Shot '8-Home-Plan'
        Invoke-Element (Get-Id 'NextStep'); [void](Wait-For { Find-Id 'PlanHeading' } 'the review')
    }
    Step 'One reversible change is approved, made and checked' {
        Invoke-Element (Get-Id 'MoreButton' (Get-Id 'PlanCommands')); Invoke-Element (Wait-For { Find-Id 'SelectNone' } 'Select none'); Wait-TextOf 'FooterText' 'No changes selected'
        Search-Plan 'lock screen'; Switch-Element (Get-Id $tips); Wait-TextOf 'FooterText' '1 change selected'; Search-Plan ''; Assert ((Get-Id 'MainStep').Current.Name -eq 'Apply 1 change') "The button says $((Get-Id 'MainStep').Current.Name)."
        Open-Dialog (Get-Id 'MainStep'); Wait-Text 'No administrator rights needed.*'; Shot '9-Approve-One'; Click-Dialog 'PrimaryButton'; Wait-TextOf 'ResultTitle' '1 change made and checked' 30; Shot '10-Results'
    }
    Step 'It is undone from the results, and Home offers to do it again' {
        Open-Dialog (Get-Id 'UndoResults'); Click-Dialog 'PrimaryButton'; Wait-TextOf 'ResultTitle' 'Your changes were undone'; Next-Step 'Done'; [void](Wait-For { Find-Id 'RedoRecent' } 'the way to do it again'); Wait-TextOf 'RecentTitle' 'Restored: *'; Shot '11-Home-Undone'
    }
    }
    }
    if ($Part -eq 'CleanupFiles') {
    Step 'Two presets are compared' {
        Open-Goals; Select-Element (Get-Id 'PresetMinimal'); Start-Sleep -Milliseconds 500; Open-Dialog (Get-Id 'ComparePresets'); [void](Wait-For { (Find-Id 'SecondPreset') -and (Get-Texts) -match '^\d+ differences? on this PC|^On this PC both give the same list' } 'the comparison'); Shot 'Cleanup-Compare'; Click-Dialog 'CloseButton'
    }
    Step 'The choices become a preset, and the list is saved without the name of the account or the PC' {
        Next-Step 'Choose what to keep'; Invoke-Element (Get-Id 'KeepEverything'); Next-Step '*'; [void](Wait-For { Find-Id 'PlanHeading' } 'the review'); Shot 'Cleanup-Minimal'
        Open-Dialog (Get-Id 'SavePreset'); Set-Text (Wait-For { Find-Id 'NewPresetName' } 'the name') 'Balanced'; Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'The name of a preset of RemedyOS was accepted.'
        Set-Text (Get-Id 'NewPresetName') 'My quiet PC'; Click-Dialog 'PrimaryButton'; Wait-Text 'Preset "My quiet PC" saved'
        foreach ($kind in 'ExportHtml', 'ExportText', 'ExportJson') { Invoke-Element (Get-Id 'MoreButton' (Get-Id 'PlanCommands')); Invoke-Element (Wait-For { Find-Id $kind } $kind); Start-Sleep 1 }
        $saved = @(Wait-For { $f = @(Get-ChildItem (Join-Path $script:Data 'Files') -ErrorAction SilentlyContinue | Where-Object Extension -In '.html', '.txt', '.json'); if ($f.Count -ge 3) { , $f } } 'three files')
        foreach ($f in $saved) { $text = Get-Content $f.FullName -Raw; Assert ($text.Length -gt $(if ($isServer) { 150 } else { 500 })) "$($f.Name) is empty."; Assert (-not $text.Contains($env:USERPROFILE) -and $text -notmatch "\b$([regex]::Escape($env:USERNAME))\b" -and $text -cnotmatch "\b$([regex]::Escape($env:COMPUTERNAME))\b") "$($f.Name) names the account or the PC." }
        [void](($saved | Where-Object Extension -EQ '.json' | Select-Object -First 1 | Get-Content -Raw) | ConvertFrom-Json)
    }
    Step 'The own preset is there, and a file with an unknown rule is refused' {
        Open-Page 'Dashboard'; Invoke-Element (Wait-For { Find-Id 'OpenCleanup' } 'the shortcut'); foreach ($back in 1..2) { if (-not (Find-Id 'ImportPreset')) { Invoke-Element (Wait-For { Find-Id 'StepBack' } 'Back'); Start-Sleep -Milliseconds 500 } }
        [void](Wait-For { Find-Name 'Open*My quiet PC*' 'Button' } 'the own preset'); Shot 'Cleanup-Own'
        $file = Join-Path $script:Data 'preset.json'; @{ Format = 'RemedyOS cleanup preset'; Schema = 1; Name = 'Theirs'; Rules = '1'; MadeOn = 'Windows 11'; Choices = @{ Preset = 'Balanced'; Overrides = @{ 'service.windefend' = 'Include' } } } | ConvertTo-Json -Depth 5 | Set-Content $file
        Invoke-Element (Get-Id 'ImportPreset'); Select-File $file; Wait-Text 'The preset could not be opened'
        @{ Format = 'RemedyOS cleanup preset'; Schema = 1; Name = 'Theirs'; Rules = '1'; MadeOn = 'Windows 11'; Choices = @{ Preset = 'Balanced'; Overrides = @{ 'setting.no-explorer-ads' = 'Keep' } } } | ConvertTo-Json -Depth 5 | Set-Content $file
        Invoke-Element (Wait-For { Find-Id 'ImportPreset' } 'the button'); Select-File $file; Wait-Text 'Preset "Theirs" opened'; Shot 'Cleanup-Imported'; Assert-Untouched
    }
    }
    if ($Part -eq 'CleanupCut') {
    Step 'An interrupted batch is shown first, and nothing goes on by itself' {
        Wait-TextOf 'NextTitle' 'Your last changes were interrupted'; Shot 'Cleanup-Cut-Home'; Invoke-Element (Get-Id 'NextStep'); Wait-Text 'RemedyOS looked at Windows again*' 60; Wait-Text 'The setting is changed.'; Wait-Text 'The setting is as it was*'; Shot 'Cleanup-Cut'
    }
    Step 'What is left goes through the review again' {
        Invoke-Element (Get-Id 'ReviewRest'); Wait-TextOf 'FooterText' $(if ($isServer) { 'No changes selected' } else { '1 change selected' }) 60; if ($isServer) { Wait-Text '*Windows Server*' } else { Assert (Test-On $messages) 'It selected something else.' }; Shot 'Cleanup-Cut-Rest'; Assert-Untouched; Assert (-not (Test-Path (Join-Path $script:Data 'cleanup-journal.json'))) 'The interrupted batch is still open.'
    }
    }
    if ($Part -eq 'Telemetry') {
    Step 'The telemetry page says what Windows sends now, and what stays' {
        Open-Page 'Telemetry'; [void](Wait-For { ($t = Find-Id 'DiagnosticLevel') -and $t.Current.Name -match 'data|Off|does not say' } 'the level' 90); Assert ((Get-TextOf 'DiagnosticSource').Length -gt 10) 'It does not say who decides.'; Shot 'Telemetry'
        Assert (Test-Button 'OpenDiagnostics') 'No way to Windows Settings.'; Expand-Element (Get-Id 'DiagnosticParts'); Start-Sleep 1; Move-Page 100; Shot 'Telemetry-Parts'; Move-Page 0
    }
    if ($isServer) { Step 'Without reviewed rules there is nothing to review' { Assert (-not (Test-Button 'ReviewTelemetry')) 'There is a review.'; Wait-TextOf 'TelemetryFooter' 'No telemetry changes selected' } } else {
    Step 'Two settings are reviewed, applied and undone, and nothing else is in the review' {
        foreach ($id in 'Plan-setting.no-advertising-id', 'Plan-setting.no-tailored-experiences') { if (-not (Test-On $id)) { Switch-Element (Get-Id $id) } }
        Wait-TextOf 'TelemetryFooter' '* telemetry change* selected'; Invoke-Element (Wait-For { if (Test-Button 'ReviewTelemetry') { Find-Id 'ReviewTelemetry' } } 'the review'); [void](Wait-For { Find-Id 'PlanHeading' } 'the review page'); Shot 'Telemetry-Review'
        Assert (-not (Find-Name 'Select for removal*' 'CheckBox')) 'Apps are in a review about telemetry.'; Invoke-Element (Get-Id 'MoreButton' (Get-Id 'PlanCommands')); Invoke-Element (Wait-For { Find-Id 'SelectNone' } 'Select none'); Wait-TextOf 'FooterText' 'No changes selected'
        foreach ($id in 'Plan-setting.no-advertising-id', 'Plan-setting.no-tailored-experiences') { Switch-Element (Get-Id $id) }; Wait-TextOf 'FooterText' '2 changes selected'; Open-Dialog (Get-Id 'MainStep'); Click-Dialog 'PrimaryButton'; Wait-TextOf 'ResultTitle' '2 changes made and checked' 30
        Open-Dialog (Get-Id 'UndoResults'); Click-Dialog 'PrimaryButton'; Wait-TextOf 'ResultTitle' 'Your changes were undone'
    }
    }
    }
    if ($Part -eq 'Drivers') {
    function Get-Run([string]$Title) { @(Get-Texts | Where-Object { $_ -eq $Title }).Count }
    Step 'The page names every device and its driver, and says that these are made up' {
        Open-Page 'Drivers'; [void](Wait-For { Find-Id 'PretendChips' } 'the note about the made-up devices' 40); Wait-Text 'NVIDIA GeForce RTX 4060 Laptop GPU*'; Wait-Text 'Intel(R) UHD Graphics*'; Wait-Text 'Realtek(R) Audio'; Wait-Text 'Windows has no driver for it.*'
        Assert ((Get-TextOf 'CheckText') -eq 'Not asked yet.') 'It asked by itself.'; Assert (-not (Find-Id 'UpdateAllDrivers')) 'There is something to install before anybody was asked.'; Shot 'Drivers'
    }
    if ($isServer) {
    Step 'On a Windows without reviewed rules, offers are only shown' {
        Invoke-Element (Get-Id 'CheckDrivers'); Wait-TextOf 'CheckText' '*need a look of yours*' 30; Shot 'Drivers-Offer'; Assert (-not (Find-Name 'Review this driver*' 'Button')) 'It could be installed.'; Assert (-not (Find-Id 'UpdateAllDrivers')) 'All could be installed.'
    }
    } else {
    Step 'Windows Update and the makers are asked when the user wants it, and nothing is installed without the review' {
        Invoke-Element (Get-Id 'CheckDrivers'); Wait-TextOf 'CheckText' '*3 drivers can be updated. 1 offer needs a look*' 30; Shot 'Drivers-Offer'; Assert ((Get-Id 'UpdateAllDrivers').Current.Name -eq 'Update all 3 drivers') "The button says $((Get-Id 'UpdateAllDrivers').Current.Name)."
        Assert (-not ((Get-Texts) -like '*GIGABYTE - Firmware*')) 'Firmware is offered.'; Open-Dialog { Find-Name 'Review this driver, Windows Update, NVIDIA*' 'Button' }; Assert ([bool](Find-Name 'License terms of *')) 'The terms were not shown.'; Click-Dialog 'CloseButton'
        Start-Sleep -Milliseconds 500; Assert (-not (Find-Id 'Dialog')) 'It goes on without the terms.'; Assert (-not (Find-Id 'RunTitle')) 'Something was installed although the review was canceled.'
    }
    Step 'One driver is approved with a tick, and the result names the old one' {
        Open-Dialog { Find-Name 'Review this driver, Windows Update, NVIDIA*' 'Button' }; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Id 'SavedWork' } 'the review'); Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'It can be approved without the tick.'; Shot 'Drivers-Review'
        Switch-Element (Get-Id 'SavedWork'); Click-Dialog 'PrimaryButton'; [void](Wait-For { ($t = Find-Id 'RunTitle') -and $t.Current.Name } 'the result' 40); Shot 'Drivers-Result'; Assert ((Get-TextOf 'RunTitle') -eq 'The new driver works') "It says: $(Get-TextOf 'RunTitle')"
        Assert ((Get-TextOf 'DriverBefore') -like 'Before: *32.0.15.6094*') 'It does not name the driver from before.'; Assert (Test-Button 'OpenDeviceManager') 'No way to Device Manager.'
    }
    Step 'The parts of a package are chosen here, and stay chosen' {
        Expand-Element (Get-Id 'DriverParts'); Select-Element (Wait-For { Find-Name 'Only the driver' 'ListItem' } 'the choice'); [void](Wait-For { -not (Find-Id 'PartSound') } 'the ticks to go'); Expand-Element (Get-Id 'DriverParts'); Select-Element (Wait-For { Find-Name 'Minimal*' 'ListItem' } 'the choice')
        Switch-Element (Wait-For { Find-Id 'PartPhysX' } 'PhysX'); Start-Sleep -Milliseconds 300; Assert ((Get-Content (Join-Path $script:Data 'drivers.json') -Raw | ConvertFrom-Json).Parts -eq 'Driver, Sound') 'The choice was not kept.'
    }
    Step 'All others are installed with one review, and the package of a maker shows how far it is' {
        Invoke-Element (Get-Id 'CheckDrivers'); Wait-TextOf 'CheckText' '*2 drivers can be updated*' 30; Open-Dialog (Get-Id 'UpdateAllDrivers'); [void](Wait-For { Find-Id 'SavedWork' } 'the review'); Assert ([bool](Find-Name 'Install 2 drivers?')) 'It is not a review of two drivers.'; Shot 'Drivers-All'
        Switch-Element (Get-Id 'SavedWork'); Click-Dialog 'PrimaryButton'; [void](Wait-For { (Get-Run 'The new driver works') -eq 2 } 'both results' 40); Shot 'Drivers-AllDone'; Assert (-not (Find-Id 'UpdateAllDrivers')) 'It offers them again.'
    }
    Step 'One of them goes back to the driver from before' {
        Open-Dialog { Find-Name 'Go back to the old driver, Intel Wi-Fi*' 'Button' }; [void](Wait-For { Find-Id 'SavedWork' } 'the review'); Shot 'Drivers-Back'; Switch-Element (Get-Id 'SavedWork'); Click-Dialog 'PrimaryButton'; Wait-Text 'The driver from before is in use again' 30; Wait-Text '*23.60.1.2*'; Shot 'Drivers-BackDone'
    }
    }
    Step 'The optional parts are listed, and a profile leads to a review of its own' {
        Select-Element (Get-Id 'ViewComponents'); Start-Sleep 1; Shot 'Drivers-Parts'; Select-Element (Get-Id 'ViewOptimize'); $profiles = Wait-For { $p = @(Get-All 'RadioButton' | Where-Object { $_.Cached.AutomationId -like 'DriverProfile*' }); if ($p.Count -ge 4) { , $p } } 'the profiles'
        $done = $false; foreach ($p in $profiles) { Select-Element $p; Start-Sleep -Milliseconds 600; Assert ([bool]((Get-Texts) -match '^(RemedyOS can do it|You do this one|Already set|Nothing to do for this one)')) 'A profile shows nothing.'; if (-not $done -and (Test-Button 'ReviewDriverSteps')) { Open-Dialog (Get-Id 'ReviewDriverSteps'); Wait-Text 'The driver is not touched.*'; Shot 'Drivers-Profile'; Click-Dialog 'CloseButton'; $done = $true } }
        if (-not $done) { '        No profile had something to switch on this PC, so no review was opened.' }; Shot 'Drivers-Optimize'
    }
    }
    # One round through the pages of the way from Home to the review, for another scale, theme or contrast. tests/vm/Test-Look.ps1 sets those
    if ($Part -eq 'Look') {
    # Not "$name", because that is also the name of the step, and then every look would overwrite the pictures of the one before
    $look = if ($env:REMEDYOS_LOOK) { $env:REMEDYOS_LOOK } else { 'Look' }; $width, $height = if ($env:REMEDYOS_SIZE) { [int[]]($env:REMEDYOS_SIZE -split 'x') } else { 1366, 768 }
    function Test-Fit([string]$Page) {
        Shot "$look-$Page"; $window = $script:Root.Current.BoundingRectangle
        foreach ($type in 'Button', 'ComboBox', 'Edit', 'CheckBox', 'RadioButton', 'TabItem') { foreach ($e in Get-All $type) { $box = $e.Current.BoundingRectangle; if ($e.Current.IsOffscreen -or $box.IsEmpty) { continue }
            if ($box.Right -gt $window.Right + 1 -or $box.Left -lt $window.Left - 1) { "$Page`: $($e.Current.Name) ($type)" } } }
    }
    Step 'The way from Home to the review fits into the window, and so do the drivers and the settings' {
        $scale = [WindowShot]::Dpi($script:App.MainWindowHandle) / 96; [WindowShot]::Size($script:App.MainWindowHandle, [Math]::Min(1920, $width * $scale), [Math]::Min(1040, $height * $scale)); Start-Sleep 1
        Write-Output "        The window has $([int]($scale * 100)) % and $($script:Root.Current.BoundingRectangle.Width) x $($script:Root.Current.BoundingRectangle.Height) dots."
        $wrong = @(Test-Fit 'Home'); Invoke-Element (Get-Id 'NextStep'); Wait-TextOf 'NextTitle' $scanned 90; $wrong += @(Test-Fit 'Home-Scanned')
        Open-Goals; $wrong += @(Test-Fit 'Goal'); Next-Step 'Choose what to keep'; $wrong += @(Test-Fit 'Keep'); Next-Step '*'; [void](Wait-For { Find-Id 'PlanHeading' } 'the review'); $wrong += @(Test-Fit 'Review')
        if ((Get-Selected) -gt 0) { Open-Dialog (Get-Id 'MainStep'); $wrong += @(Test-Fit 'Approve'); Click-Dialog 'CloseButton' }
        foreach ($page in 'Telemetry', 'Drivers', 'Games', 'Health', 'Settings', 'Services') { Open-Page $page; Start-Sleep 2; $wrong += @(Test-Fit $page) }
        Assert (-not $wrong) "Outside of the window: $($wrong -join '; ')"
    }
    }
    # Walks around every page with Tab, like somebody without a mouse. What can be used must be reached, and has to say what it is
    if ($Part -like 'Reach*') {
    $script:Focused = [Windows.Automation.PropertyCondition]::new($script:Ae::HasKeyboardFocusProperty, $true)
    function Get-Name($Element) { $c = $Element.Current; "$($c.ControlType.ProgrammaticName -replace '^ControlType\.') '$(if ($c.Name.Length -gt 60) { $c.Name.Substring(0, 60) } else { $c.Name })' $($c.AutomationId)".Trim() }
    function Get-Key($Element) { try { $Element.GetRuntimeId() -join '.' } catch { '' } }
    # One key, and then what has the focus. Windows needs a moment to pass it on
    function Send-Key([int]$Key, [string]$From) {
        if (-not [WindowShot]::Key($script:App.MainWindowHandle, $Key)) { throw 'No part of the window has the keyboard.' }
        foreach ($n in 1..12) { Start-Sleep -Milliseconds 25; $e = $script:Root.FindFirst($script:Tree::Descendants, $script:Focused); if ($e -and (Get-Key $e) -ne $From) { return $e } }; $e
    }
    # Inside of these, the arrow keys move, and Tab only visits one entry
    function Test-InList($Element) {
        $walk = [Windows.Automation.TreeWalker]::ControlViewWalker; $e = $Element
        foreach ($n in 1..14) { if (-not $e -or $e -eq $script:Root) { return $false }; if ($e.Current.ControlType.ProgrammaticName -match '\.(List|ListItem|Tab|TabItem|Tree|TreeItem|DataGrid|DataItem|Menu|MenuItem|Spinner|ScrollBar)$') { return $true }; $e = $walk.GetParent($e) }
        $false
    }
    function Test-Reach([string]$Page) {
        $seen = [ordered]@{}; $nameless = @(); $e = $null; $first = $null
        foreach ($n in 1..600) {
            $e = Send-Key 9 $(if ($e) { Get-Key $e } else { '' }); if (-not $e) { continue }
            # On a slow PC the page may just be drawn again, and what was found is gone. Then look at what has the keyboard now
            foreach ($again in 1..5) { try { if ($e.Current.ControlType) { break } } catch { }; Start-Sleep -Milliseconds 200; $now = $script:Root.FindFirst($script:Tree::Descendants, $script:Focused); if ($now) { $e = $now } }
            $key = Get-Key $e; if (-not $key) { continue }
            if (-not $first) { $first = $key } elseif ($key -eq $first) { break }
            if (-not $seen.Contains($key)) { try { $seen[$key] = Get-Name $e; if (-not $e.Current.Name) { $nameless += "$Page`: $($seen[$key]), class $($e.Current.ClassName)" } } catch { } }
        }
        $script:Stops += $seen.Count; if ($script:Shots) { "$Page, $($seen.Count) stops", ($seen.Values | ForEach-Object { "  $_" }), '' | Out-File -Encoding utf8 -Append (Join-Path $script:Shots "$Part.txt") }
        $wanted = [Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new($script:Ae::IsKeyboardFocusableProperty, $true), [Windows.Automation.PropertyCondition]::new($script:Ae::IsEnabledProperty, $true))
        foreach ($x in $script:Root.FindAll($script:Tree::Descendants, $wanted)) {
            try { $type = $x.Current.ControlType.ProgrammaticName -replace '^ControlType\.'; if ($type -notin 'Button', 'CheckBox', 'Hyperlink', 'Edit', 'ComboBox', 'Slider', 'RadioButton', 'SplitButton' -or $seen.Contains((Get-Key $x)) -or $x.Current.BoundingRectangle.IsEmpty -or (Test-InList $x)) { continue }; "$Page`: not reached: $(Get-Name $x)" } catch { }
        }
        $nameless | Select-Object -Unique
        if ($n -ge 600) { "$Page`: Tab did not come back to the start" }
    }
    # The goals are one choice, and there people also expect the arrow keys
    function Test-Arrows {
        $goals = @(Get-All 'RadioButton' | Where-Object { $_.Current.AutomationId -like 'Preset*' }).Count; $e = $null
        foreach ($n in 1..80) { $e = Send-Key 9 $(if ($e) { Get-Key $e } else { '' }); if ($e -and $e.Current.AutomationId -like 'Preset*') { break } }
        $been = @{ $e.Current.AutomationId = 1 }
        foreach ($key in (@(0x27, 0x28, 0x25) * $goals)) { $e = Send-Key $key (Get-Key $e); if ($e -and $e.Current.AutomationId -like 'Preset*') { $been[$e.Current.AutomationId] = 1 } }
        if ($been.Count -lt $goals) { "Goals: the arrow keys reached $($been.Count) of $goals`: $(@($been.Keys) -join ', ')" }
        if ($script:Shots) { "Goals, by arrow keys: $(@($been.Keys) -join ', ')" | Out-File -Encoding utf8 -Append (Join-Path $script:Shots "$Part.txt") }
    }
    if ($Part -eq 'Reach1') { Step 'The content of the window takes the keyboard when the frame gets it' {
        $w = $script:App.MainWindowHandle; foreach ($n in 1..3) { [void](New-Object -ComObject WScript.Shell).AppActivate($script:App.Id); Start-Sleep 1; Assert ([WindowShot]::FocusName($w) -eq 'InputSiteWindowClass') "The keyboard stayed with $([WindowShot]::FocusName($w))." }
    } }
    Step 'Tab reaches everything that can be used, on every third page, and each stop has a name' {
        [WindowShot]::AllKeysUp($script:App.MainWindowHandle); $script:Stops = 0; $third = [int]($Part -replace '\D') - 1; $pages = @(Get-PageIds | Where-Object { $_ -ne 'Registry' }); $wrong = @()
        for ($i = $third; $i -lt $pages.Count; $i += 3) { Open-Page $pages[$i]; Start-Sleep 2; if ($pages[$i] -eq 'Telemetry') { [void](Get-Sure { Find-Id 'OpenDiagnostics' } 'the page after its scan') }; $wrong += @(Test-Reach $pages[$i]) }
        if ($third -eq 1) { Open-Goals; $wrong += @(Test-Arrows); Next-Step 'Choose what to keep'; $wrong += @(Test-Reach 'Keep') }
        if ($third -eq 2) { Open-Goals; Next-Step 'Choose what to keep'; Next-Step '*'; [void](Wait-For { Find-Id 'PlanHeading' } 'the review'); $wrong += @(Test-Reach 'Review'); Switch-Element (Get-Id 'AdvancedView'); [void](Wait-For { Get-Setting 'AdvancedMode' } 'the advanced view'); Start-Sleep 1; $wrong += @(Test-Reach 'Review-Advanced') }
        if ($third -eq 0) { Switch-Element (Get-Id 'AdvancedView'); [void](Wait-For { Get-Setting 'AdvancedMode' } 'the advanced view'); Open-Page 'Registry'; Start-Sleep 2; $wrong += @(Test-Reach 'Registry') }
        Assert (-not $wrong) ($wrong -join "`n        "); "        $($script:Stops) stops."
    }
    }
    # With real keys and the mouse, for which the window has to be in front. So these parts are not in the normal run, and only for a PC that nobody uses
    if ($Part -in 'Keys', 'Mouse') {
    Add-Type -AssemblyName System.Windows.Forms
    function Send([string]$Keys, [int]$Times = 1) { foreach ($n in 1..$Times) { [Windows.Forms.SendKeys]::SendWait($Keys); Start-Sleep -Milliseconds 120 } }
    function Get-Focus { $script:Ae::FocusedElement.Current }
    $shell = New-Object -ComObject WScript.Shell
    # Windows itself may open a window or the Start menu in front, and then the keys would go there
    function Set-Front {
        if ((Get-Process -Id (Get-Focus).ProcessId -ErrorAction SilentlyContinue).Name -in 'StartMenuExperienceHost', 'SearchHost', 'ShellExperienceHost') { Send '{ESC}'; Start-Sleep -Milliseconds 700 }
        # The page about privacy that Windows shows to a new account covers the whole screen, and comes back when it was closed. Only the throwaway PCs of GitHub have it
        if ($env:GITHUB_ACTIONS) { Get-Process WWAHost, UserOOBEBroker -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 300 }
        if ((Get-Focus).ProcessId -ne $script:App.Id) { [void]$shell.AppActivate($script:App.Id); Start-Sleep -Milliseconds 700 }
        (Get-Focus).ProcessId -eq $script:App.Id
    }
    }
    if ($Part -eq 'Keys') {
    function Step-To([string]$Id, [string]$Key = '{TAB}', [int]$Most = 80) { foreach ($n in 0..$Most) { if ((Get-Focus).ProcessId -ne $script:App.Id) { [void](Set-Front) }; if ((Get-Focus).AutomationId -like $Id) { return }; Send $Key }; throw "'$Id' was not reached with $Key. The focus is on '$((Get-Focus).Name)' of $((Get-Process -Id (Get-Focus).ProcessId).ProcessName), and the keyboard with $([WindowShot]::FocusName($script:App.MainWindowHandle))." }
    Step 'From Home over the scan to the review with nothing but the keyboard' {
        [void](Wait-For { Set-Front } 'the window in front')
        Step-To 'NextStep'; Shot 'Keys-Focus'; Send ' '; Wait-TextOf 'NextTitle' $scanned 90
        # The scan takes a while, and Windows' own page can come back meanwhile. Only then the keys are pressed again
        [void](Wait-For { Set-Front } 'the window in front after the scan'); Send '^k'; $others = @()
        foreach ($n in 1..40) { $f = Get-Focus; if ($f.AutomationId -eq 'PaletteBox') { break }; if ($f.ProcessId -ne $script:App.Id) { $others += (Get-Process -Id $f.ProcessId -ErrorAction SilentlyContinue).ProcessName; if (Set-Front) { Send '^k' } }; Start-Sleep -Milliseconds 250 }
        Assert ((Get-Focus).AutomationId -eq 'PaletteBox') "Ctrl+K did not open the search. The focus is on '$((Get-Focus).Name)' of $((Get-Process -Id (Get-Focus).ProcessId).ProcessName)$(if ($others) { ', and these had it meanwhile: ' + (($others | Select-Object -Unique) -join ', ') })."; Send 'clean up windows'; Start-Sleep -Milliseconds 500; Send '{ENTER}'; [void](Wait-For { ($b = Find-Id 'MainStep') -and $b.Current.IsEnabled } 'the goals' 60)
        Step-To 'Preset*'; Send '{DOWN}'; Start-Sleep -Milliseconds 300; Assert ((Get-Focus).AutomationId -like 'Preset*') 'The arrow left the goals.'; Step-To 'MainStep'; Send ' '; [void](Wait-For { Find-Id 'KeepGamePass' } 'what to keep')
        Step-To 'KeepBluetooth'; $was = Test-On 'KeepBluetooth'; Send ' '; Assert ((Test-On 'KeepBluetooth') -ne $was) 'Space did not change the tick.'; Send ' '; Step-To 'MainStep'; Send ' '; [void](Wait-For { Find-Id 'PlanHeading' } 'the review'); if ($isServer) { Assert-Untouched; return }; Step-To 'Plan-*'; Shot 'Keys-Review'
        Step-To 'MainStep'; Send ' '; [void](Wait-For { Find-Id 'Dialog' } 'the question'); Shot 'Keys-Approve'; Send '{ESC}'; [void](Wait-For { -not (Find-Id 'Dialog') } 'Escape to close it'); Assert ((Get-Focus).AutomationId -eq 'MainStep') "The focus went to '$((Get-Focus).Name)' and not back."
        Send '%{LEFT}'; Start-Sleep 1; Assert-Untouched
    }
    }
    # The same with the real mouse, and with sounds
    if ($Part -eq 'Mouse') {
    Add-Type -TypeDefinition 'public static class Mouse { [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern int GetSystemMetrics(int what); [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void mouse_event(uint what, int x, int y, uint data, System.IntPtr extra); }'
    # Two rows of dots above the button, where it only is while it is lifted, and four columns at its left edge, which are free while it is pressed
    function Get-Dots($Place, [switch]$Left) {
        $size = if ($Left) { [Drawing.Size]::new(4, 9) } else { [Drawing.Size]::new(40, 2) }
        $from = if ($Left) { [Drawing.Point]::new($Place.X, $Place.Y + $Place.Height / 2) } else { [Drawing.Point]::new($Place.X + $Place.Width / 2, $Place.Y - 2) }
        $b = [Drawing.Bitmap]::new($size.Width, $size.Height); $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($from, [Drawing.Point]::Empty, $size)
        (0..($size.Height - 1) | ForEach-Object { $y = $_; 0..($size.Width - 1) | ForEach-Object { $b.GetPixel($_, $y).Name } }) -join ' '; $g.Dispose(); $b.Dispose()
    }
    # As input of a mouse, in parts of the screen. SetCursorPos only puts the pointer somewhere, and the window did not react to that
    function Move-Mouse([double]$X, [double]$Y) {
        foreach ($try in 1..5) {
            foreach ($n in 2, 1, 0) { [Mouse]::mouse_event(0x8001, [Math]::Ceiling(([int]$X + $n) * 65536 / [Mouse]::GetSystemMetrics(0)), [Math]::Ceiling([int]$Y * 65536 / [Mouse]::GetSystemMetrics(1)), 0, 0); Start-Sleep -Milliseconds 60 }; Start-Sleep -Milliseconds 700
            $there = $script:Ae::FromPoint([Windows.Point]::new([int]$X, [int]$Y)).Current; if ($there.ProcessId -eq $script:App.Id) { return }
            # The PCs of GitHub sometimes open a window of their own above it, such as one of wsl.exe
            $other = "'$($there.Name)' of $((Get-Process -Id $there.ProcessId -ErrorAction SilentlyContinue).ProcessName)"; "        In front of the window: $other" | Out-Host; [void]$shell.AppActivate($script:App.Id); Start-Sleep -Milliseconds 700
        }
        throw "The pointer is on $other, which stays above the window."
    }
    # The knob of a switch is at the bottom left, below its text
    function Press-Mouse([string]$Id, [switch]$Knob) { $r = (Get-Id $Id).Current.BoundingRectangle; if ($Knob) { Move-Mouse ($r.X + 20) ($r.Bottom - 16) } else { Move-Mouse ($r.X + $r.Width / 2) ($r.Y + $r.Height / 2) }; [Mouse]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 60; [Mouse]::mouse_event(4, 0, 0, 0, 0) }
    Step 'A button lifts under the mouse, gives way when it is pressed, and works although its page goes away with the click' {
        [void](Wait-For { Set-Front } 'the window in front')
        Open-Page 'Settings'; Switch-Element (Get-Sure { Find-Id 'Sounds' } 'the switch for sounds'); [void](Wait-For { Get-Setting 'Sounds' } 'sounds')
        Open-Page 'Dashboard'; $card = (Get-Sure { Find-Id 'OpenAppCenter' } 'the card').Current.BoundingRectangle; Move-Mouse ($card.X + $card.Width / 2) ($card.Y + $card.Height / 2); Move-Mouse ($card.X - 12) ($card.Y - 9); $rest = Get-Dots $card
        Move-Mouse ($card.X + $card.Width / 2) ($card.Y + $card.Height / 2); $lifted = Get-Dots $card; $edge = Get-Dots $card -Left; Shot 'Mouse-Over'; Assert ($lifted -ne $rest) 'It does not lift.'
        Move-Mouse ($card.X - 12) ($card.Y - 9); Assert ((Get-Dots $card) -eq $rest) 'It does not come back.'
        Move-Mouse ($card.X + $card.Width / 2) ($card.Y + $card.Height / 2); [Mouse]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 500; $pressed = Get-Dots $card -Left; Shot 'Mouse-Down'; [Mouse]::mouse_event(4, 0, 0, 0, 0)
        Assert ($pressed -ne $edge) 'It does not give way.'; [void](Wait-For { Find-Id 'AppSearch' } 'the App Center')
    }
    Step 'The menu, a switch and a dialog work with the mouse' {
        Press-Mouse 'NavSettings'; [void](Wait-For { Find-Id 'Sounds' } 'the settings'); Start-Sleep 1; Press-Mouse 'Sounds' -Knob; [void](Wait-For { -not (Get-Setting 'Sounds') } 'no sounds')
        Open-Goals; Next-Step 'Choose what to keep'; Next-Step '*'; [void](Wait-For { Find-Id 'PlanHeading' } 'the review'); Start-Sleep 1; Press-Mouse 'MainStep'
        # Without reviewed rules the review is empty, and its button leads back
        if ($isServer) { [void](Wait-For { Find-Id 'PresetBalanced' } 'the goals again'); Assert-Untouched; return }
        [void](Wait-For { Find-Id 'Dialog' } 'the question'); Start-Sleep 1
        Press-Mouse 'CloseButton'; [void](Wait-For { -not (Find-Id 'Dialog') } 'Cancel to close it'); Assert-Untouched
    }
    }
    # Not part of the normal run, because it puts full load on the processor and the graphics chips
    if ($Part -eq 'AllBenchmarks') {
    Step 'All benchmarks run one after the other, and each one has a result' {
        Open-Page 'Benchmark'; Select-Element (Get-Id 'TabTests'); Invoke-Element (Wait-For { Find-Id 'BenchAll' } 'the button'); Start-Sleep 2; [void](Wait-For { (Find-Id 'BenchAll').Current.IsEnabled } 'the end of all tests' 170); Shot 'Benchmark-All'
        Assert (-not (Find-Name '*did not finish')) "Some tests failed: $((Get-Texts) -match '^(Graphics|Storage|Memory|Processor|Connection|Use while).*: ' -join '; ')"
        $done = @(Get-Content (Join-Path $script:Data 'benchmarks.json') -Raw | ConvertFrom-Json | ForEach-Object { $_ }); Assert ($done.Count -eq 8) "Only $($done.Count) of 8 tests have a result."
        foreach ($t in $done) { "        $($t.Test): $(($t.Results | ForEach-Object { '{0} {1:0.#} {2}' -f $_.Name, $_.Value, $_.Unit }) -join ', ')" }
    }
    }
    if ($Part -like 'Scale*') {
    # Windows makes everything larger at a high display scale, and a window then has less room. Changing the scale of the real screen
    # is not something a test should do, so the window gets the room that 200 % leaves on a full-HD screen
    Step 'Every second page fits into the room that a display scale of 200 % leaves' {
        [WindowShot]::Size($script:App.MainWindowHandle, 960, 540); Start-Sleep 1; $window = $script:Root.Current.BoundingRectangle; $wrong = @()
        [void](Wait-For { $window = $script:Root.Current.BoundingRectangle; $window.Width -le 970 } 'the small window')
        $pages = @(Get-PageIds); $half = [int]($Part -eq 'Scale2')
        foreach ($page in @(0..($pages.Count - 1) | Where-Object { $_ % 2 -eq $half } | ForEach-Object { $pages[$_] })) {
            Open-Page $page; Start-Sleep 1; Shot "Small-$page"
            foreach ($type in 'Button', 'ComboBox', 'Edit', 'CheckBox') { foreach ($e in Get-All $type) {
                $box = $e.Current.BoundingRectangle; if ($e.Current.IsOffscreen -or $box.IsEmpty) { continue }
                if ($box.Right -gt $window.Right + 1 -or $box.Left -lt $window.Left - 1) { $wrong += "$page`: $($e.Current.Name) ($type) from $([int]($box.Left - $window.Left)) to $([int]($box.Right - $window.Left))" } } }
        }
        Assert (-not $wrong) "Outside of the window: $($wrong -join '; ')"
    }
    }
    if ($Part -like 'App?*' -and $Part -ne 'Apps') {
    function Open-Tab([string]$Name) { Select-Element (Wait-For { Find-Id "Tab$Name" } "the tab $Name") }
    function Search-App([string]$Words) { Set-Text (Wait-For { Find-Id 'AppSearch' } 'AppSearch') $Words; Start-Sleep -Milliseconds 300 }
    function Get-Tick([string]$Name) { Wait-For { Find-Name "Select $Name" 'CheckBox' } "the box of $Name" }
    function Test-Ticked($Box) { $Box.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On' }
    function Select-App([string]$Name) { Search-App $Name; Switch-Element (Get-Tick $Name) }
    function Wait-Selected([int]$Count) { Wait-TextOf 'AppReview' "Review selection ($Count)" }
    function Select-Item([string]$Box, [string]$Name) { Expand-Element (Get-Id $Box); Select-Element (Wait-For { Find-Name $Name 'ListItem' } $Name); Start-Sleep -Milliseconds 400 }
    function Open-Menu([string]$Id) { Invoke-Element (Get-Id 'AppMore'); Wait-For { Find-Id $Id } $Id }
    }
    if ($Part -eq 'Sound') {
    Step 'The sound devices are those of Windows, outputs and inputs apart' {
        Open-Page 'Sound'; [void](Wait-For { (Get-TextOf 'SoundSummary') -notlike 'Reading*' } 'the devices'); $summary = Get-TextOf 'SoundSummary'; Shot 'Sound'
        Assert ($summary -match '^\d+ outputs? and \d+ inputs? in use|knows no sound device|does not list') "It says: $summary"
        $sliders = @(Get-All 'Slider' | Where-Object { $_.Cached.Name -like 'Volume of *' }); if ($summary -match '^(\d+) outputs? and (\d+) inputs?') { Assert ($sliders.Count -eq [int]$Matches[1] + [int]$Matches[2]) "$($sliders.Count) sliders, but: $summary" }
    }
    Step 'Volume and mute follow the user, and stay in the sandbox' {
        $slider = Find-Optional 'Volume of *' 'Slider'; Open-Page 'Sound'
        if ($slider) {
            $range = $slider.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern); $new = if ($range.Current.Value -eq 33) { 44 } else { 33 }
            $range.SetValue($new); Wait-Text "$new %"; Start-Sleep -Seconds 4; Assert ($range.Current.Value -eq $new) "The slider went back to $($range.Current.Value)."
            $mute = Get-Named 'Mute *' 'Button'; $was = $mute.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
            Switch-Element $mute; Start-Sleep -Seconds 4; Assert ($mute.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne $was) 'Mute went back.'; Shot 'Sound-Changed'; Switch-Element $mute
        } else { '        Not tried here: on this PC there was nothing to choose.' }
        Move-Page 100; Shot 'Sound-End'; Move-Page 0; Open-Page 'Dashboard'; Open-Page 'Sound'; if ($slider) { Wait-Text "$new %" }
    }
    }
    if ($Part -eq 'Displays') {
    Step 'Every screen shows its resolution, refresh rate, scale and HDR' {
        Open-Page 'Graphics'; [void](Wait-For { (Get-TextOf 'ScreensText').Length -gt 0 } 'the screens'); Shot 'Displays'; $texts = Get-Texts
        $screens = @($texts | Where-Object { $_ -eq 'Refresh rate' }).Count; foreach ($what in 'Resolution', 'Scale', 'HDR', 'Color', 'Connected') { Assert (@($texts | Where-Object { $_ -eq $what }).Count -eq $screens) "$what is missing." }
        if ((Get-TextOf 'ScreensText') -notlike 'Windows reports no screen*') { Assert ([bool]($texts -match '^\d+ . \d+$')) 'No resolution.'; Assert ([bool]($texts -match '^\d+([.,]\d+)? Hz')) 'No refresh rate.' }
    }
    Step 'Every graphics chip has its driver, and new ones are on their own page' {
        $texts = Get-Texts; foreach ($gpu in Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -match '^PCI.VEN_(10DE|1002|8086)' }) { Assert ([bool]($texts -like "$($gpu.DriverVersion)*")) "The driver $($gpu.DriverVersion) is missing." }; Assert (Test-Button 'OpenDrivers') 'No way to the drivers.'; Assert (-not (Find-Name 'Drivers from *' 'Button')) 'It still sends people to a website.'
        Assert ((Get-TextOf 'GameChipText').Length -gt 30) 'Nothing about the chip for games.'; Move-Page 30; Shot 'Displays-Chips'
    }
    }
    if ($Part -eq 'Devices') {
    Step 'Devices: every core and every thread is there' {
        Open-Page 'Devices'; [void](Wait-For { (Find-Id 'CoresText') -and (Get-TextOf 'CoresText') } 'the cores'); $text = Get-TextOf 'CoresText'; $cpu = @(Get-CimInstance Win32_Processor); $cores = ($cpu | Measure-Object NumberOfCores -Sum).Sum; $threads = ($cpu | Measure-Object NumberOfLogicalProcessors -Sum).Sum
        Assert ($text -like "$cores cores run $threads threads*") "It says: $text"; Shot 'Devices'
    }
    Step 'Devices: interrupts are measured when the user asks' {
        Assert ((Get-TextOf 'InterruptsText') -eq 'Not measured yet.') 'It measured by itself.'; Invoke-Element (Get-Id 'MeasureInterrupts'); Wait-TextOf 'InterruptsText' '*interrupts a second*' 20
        Move-Page 25; $rows = @(Get-Texts | Where-Object { $_ -match '^Thread \d+$' }); Assert ($rows.Count -gt 0) 'No rows.'; Shot 'Devices-Interrupts'
    }
    Step 'Devices: cards, USB and Bluetooth can be searched' {
        Assert ((Get-TextOf 'PciText') -match '^(\d+) connected$') "Cards: $(Get-TextOf 'PciText')"; $all = $Matches[1]; Assert ((Get-TextOf 'UsbText') -match 'connected|none') 'USB says nothing.'; Assert ((Get-TextOf 'BluetoothText').Length -gt 10) 'Bluetooth says nothing.'
        Move-Page 70; Shot 'Devices-List'; Set-Text (Wait-For { Find-Id 'DevicesSearch' } 'DevicesSearch') 'xyznothing'; Wait-TextOf 'PciText' "0 of $all"; Set-Text (Wait-For { Find-Id 'DevicesSearch' } 'DevicesSearch') ''; Wait-TextOf 'PciText' "$all connected"; Move-Page 100; Shot 'Devices-End'
    }
    Step 'Firmware and Security: what Windows says, and nothing to switch off' {
        Open-Page 'Firmware'; $version = (Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS').BIOSVersion; if ($version) { Wait-Text "$version*" }
        foreach ($title in 'Secure Boot', 'TPM', 'Memory integrity', 'Antivirus', 'Firewall', 'User Account Control', 'Windows Update', 'Windows version', 'Smart App Control') { Wait-Text $title 40 }; Shot 'Firmware'; Move-Page 100; Shot 'Firmware-End'
        Assert (@(Get-All 'CheckBox').Count -eq 0) 'There is a switch on a page that only reads.'
        Move-Page 0; Open-Dialog (Get-Id 'OpenSetupHelp'); Click-Dialog 'CloseButton'
    }
    }
    if ($Part -eq 'Tools') {
    Step 'Windows Tools: every tool can be found, and those that are missing say so' {
        Open-Page 'Tools'; Wait-TextOf 'ToolsCount' '* tools'; $all = Get-TextOf 'ToolsCount'; Assert (@(Get-All 'Button' | Where-Object { $_.Cached.Name -like 'Open *' }).Count -ge 25) "Too few: $all"; Shot 'Tools'
        $manager = Get-Named 'Open Device Manager' 'Button'; Assert ($manager -and $manager.Cached.IsEnabled) 'No Device Manager.'
        $policy = Get-Named 'Open Local Group Policy Editor' 'Button'; Assert ($policy.Cached.IsEnabled -eq (Test-Path "$env:SystemRoot\System32\gpedit.msc")) 'The policy editor is offered wrongly.'
        Set-Text (Wait-For { Find-Id 'ToolsSearch' } 'ToolsSearch') 'crash'; Wait-TextOf 'ToolsCount' '* of *'; [void](Wait-For { Find-Name 'Open Reliability Monitor' 'Button' } 'the tool for crashes'); Set-Text (Wait-For { Find-Id 'ToolsSearch' } 'ToolsSearch') ''; Wait-TextOf 'ToolsCount' $all; Move-Page 60; Shot 'Tools-List'; Move-Page 0
    }
    Step 'Repairs that change something ask first, and the sandbox starts none' {
        $before = @(Get-Process sfc, Dism, DismHost -ErrorAction SilentlyContinue).Count
        Open-Dialog (Get-Id 'RepairRepairFiles'); Shot 'Tools-Ask'; Click-Dialog 'CloseButton'; Assert (-not (Find-Name 'Not available in the sandbox*')) 'Cancel started something.'
        Open-Dialog (Get-Id 'RepairRepairFiles'); Click-Dialog 'PrimaryButton'; Wait-Text 'Not available in the sandbox*'; Invoke-Element (Get-Id 'RepairCheckImage'); [void](Wait-For { @(Get-Texts | Where-Object { $_ -like 'Not available in the sandbox*' }).Count -eq 2 } 'the second answer'); Shot 'Tools-Result'
        Assert (@(Get-Process sfc, Dism, DismHost -ErrorAction SilentlyContinue).Count -le $before) 'A repair of Windows is running.'
    }
    }
    if ($Part -eq 'AppCenter') {
    $five = 'Firefox', 'Steam', 'Discord', '7-Zip', 'OBS Studio'
    Step 'App Center: the catalogue is there at once, and it asks before it goes online' {
        Open-Page 'AppCenter'; Wait-TextOf 'AppStatus' 'Sandbox:*not compared yet*'; Assert ([int](Get-TextOf 'AppCount') -ge 150) "Only $(Get-TextOf 'AppCount') apps."
        Shot 'AppCenter-Ask'; Invoke-Element (Get-Id 'AppAllow'); Wait-TextOf 'AppStatus' '*Versions compared today*'; Assert (-not (Find-Id 'AppAllow')) 'It still asks.'
        $saved = Get-Content (Join-Path $script:Data 'app-center.json') -Raw | ConvertFrom-Json; Assert ($saved.CheckOnOpen -eq $true) 'The answer was not saved.'
    }
    Step 'App Center: five apps are found one after the other, and stay selected during searches and in other views' {
        foreach ($n in 0..4) { Select-App $five[$n]; Wait-Selected ($n + 1) }
        Search-App ''; Shot 'AppCenter-Tiles'; Switch-Element (Get-Id 'AppAsList'); [void](Wait-For { Find-Id 'AppLines' } 'the list'); Shot 'AppCenter-List'; Wait-Selected 5
        Open-Page 'Dashboard'; Open-Page 'AppCenter'; Wait-Selected 5; $names = Get-TextOf 'AppSelected'; foreach ($name in $five) { Assert ($names -like "*$name*") "$name is missing in: $names" }
        Assert ([bool](Find-Id 'AppLines')) 'The kind of view was forgotten.'; Search-App 'Steam'; Assert (Test-Ticked (Get-Tick 'Steam')) 'The tick is gone.'; Search-App ''
    }
    Step 'App Center: the review shows all five, with one update, and nothing runs before the approval' {
        Open-Dialog (Get-Id 'AppReview'); $dialog = Get-Id 'Dialog'; $boxes = @(Get-All 'CheckBox' $dialog | ForEach-Object { $_.Cached.Name }); Shot 'AppCenter-Review'
        foreach ($name in $five) { Assert ($boxes -contains $name) "$name is missing in the review: $($boxes -join ', ')" }
        Assert ((Get-Id 'PrimaryButton' $dialog).Current.Name -eq 'Install 4 and update 1') "The button says $((Get-Id 'PrimaryButton' $dialog).Current.Name)"
        Click-Dialog 'CloseButton'; Open-Tab 'Queue'; Wait-Text 'Nothing is waiting*'; Assert (-not (Get-TextOf 'AppQueueText')) 'Something runs without approval.'
    }
    Step 'App Center: the queue runs, the failed one is tried again, and then everything is there' {
        Open-Dialog (Get-Id 'AppReview'); Click-Dialog 'PrimaryButton'; Wait-Text 'Downloading*' 10; Shot 'AppCenter-Queue'
        Wait-TextOf 'AppQueueText' '4 of 5 worked' 40; Wait-Text '*download was interrupted*0x80072EFD*'; Shot 'AppCenter-Failed'
        Assert ((Get-TextOf 'AppRetry') -eq 'Try the failed one again') "The button says $(Get-TextOf 'AppRetry')"; Invoke-Element (Get-Id 'AppRetry'); Wait-TextOf 'AppQueueText' '5 of 5 worked' 20
        Wait-TextOf 'AppStatus' '*Versions compared*'; Invoke-Element (Wait-For { Find-Id 'AppReview' } 'the review'); Wait-Text 'Everything you selected is there'
        $log = (Get-ChildItem $script:Data -Recurse -Filter *.log | ForEach-Object { Get-Content $_.FullName -Raw }) -join ''; Assert ($log -like '*Discord.Discord: Offline*' -and $log -like '*Discord.Discord: Done*') 'The log does not tell what happened.'
    }
    Step 'App Center: the selection is exported, and imported again after a preview' {
        Invoke-Element (Get-Id 'AppExport'); Wait-Text '5 apps exported'; $file = (Get-ChildItem (Join-Path $script:Data 'Files') -Filter '*.remedyos-apps.json' | Select-Object -First 1).FullName
        $list = Get-Content $file -Raw | ConvertFrom-Json; Assert ($list.apps.Count -eq 5 -and $list.version -eq 1) 'The file is wrong.'; Assert ((Get-Content $file -Raw) -notlike "*$env:COMPUTERNAME*") 'The file names this PC.'
        Invoke-Element (Get-Id 'AppClear'); Wait-Selected 0; Invoke-Element (Open-Menu 'AppImport'); Select-File $file; [void](Wait-For { Find-Id 'Dialog' } 'the preview'); Shot 'AppCenter-Import'; Click-Dialog 'CloseButton'; Wait-Selected 0
        Invoke-Element (Open-Menu 'AppImport'); Select-File $file; [void](Wait-For { Find-Id 'Dialog' } 'the preview'); Click-Dialog 'PrimaryButton'; Wait-Selected 5
        $bad = Join-Path $script:Data 'bad.json'; '{"format":"remedyos-apps","version":1,"name":"x","apps":[{"id":"a b; calc","source":"winget"}]}' | Set-Content $bad
        Invoke-Element (Open-Menu 'AppImport'); Select-File $bad; Wait-Text 'This list was not taken over'; Wait-Selected 5
    }
    Step 'App Center: installed programs are listed, and removing one needs a clear yes' {
        Open-Tab 'Installed'; [void](Wait-For { Find-Name 'Example printer software*' 'ListItem' } 'the program that only Windows knows'); Assert (-not (Find-Name 'Mark Example printer software for removal' 'CheckBox')) 'It could be marked.'; Shot 'AppCenter-Installed'
        Switch-Element (Get-Named 'Mark VLC* for removal' 'CheckBox'); Wait-TextOf 'AppReviewRemoval' 'Review removal (1)'; Open-Dialog (Get-Id 'AppReviewRemoval')
        Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'It can be approved without the tick.'; Shot 'AppCenter-Removal'; Approve-Risk; Wait-TextOf 'AppQueueText' '6 of 6 worked' 20
        Open-Tab 'Installed'; [void](Wait-For { -not (Find-Name 'VLC*' 'ListItem') } 'VLC to go away')
    }
    }
    if ($Part -eq 'AppLists') {
    Step 'App Center: filters, favorites and the search in the whole catalogue' {
        Open-Page 'AppCenter'; Invoke-Element (Wait-For { Find-Id 'AppNotNow' } 'the question'); $all = [int](Get-TextOf 'AppCount')
        Select-Item 'AppCategory' 'Browsers'; Wait-TextOf 'AppCount' "* of $all"; $few = [int]((Get-TextOf 'AppCount') -split ' ')[0]; Assert ($few -ge 5 -and $few -lt 60) "$few browsers."
        Search-App 'firefox'; Invoke-Element (Wait-For { Find-Name 'Add Firefox to the favorites' 'Button' } 'the star'); Search-App ''; Select-Item 'AppCategory' 'All categories'; Select-Item 'AppCondition' 'Favorites'; Wait-TextOf 'AppCount' "1 of $all"
        Select-Item 'AppCondition' 'Installed or not'; Search-App 'example tool'; Invoke-Element (Wait-For { Find-Id 'AppSearchMore' } 'the button to search more'); [void](Get-Tick 'Example Tool'); Wait-Text '*found by search*'; Shot 'AppCenter-Search'
        Switch-Element (Get-Tick 'Example Tool'); Wait-Selected 1; Search-App ''; Select-Item 'AppCondition' 'Selected'; [void](Get-Tick 'Example Tool'); Invoke-Element (Get-Id 'AppClear'); Wait-Selected 0; Select-Item 'AppCondition' 'Installed or not'
    }
    Step 'App Center: the details of an app name its source, and work without a selection' {
        Search-App 'OBS Studio'; Open-Dialog (Wait-For { Find-Name 'Details of OBS Studio' 'Button' } 'the details'); [void](Wait-For { Find-Name '*OBSProject.OBSStudio*' } 'the package'); Shot 'AppCenter-Details'; Click-Dialog 'CloseButton'; Search-App ''
    }
    Step 'App Center: installer files are named with their maker, and only a kind that can work without a window is taken' {
        # Made-up files. The sandbox never starts one
        $files = foreach ($f in @{ Name = 'known.exe'; Mark = 'Inno Setup Setup Data (6.4.0)' }, @{ Name = 'other.exe'; Mark = 'nothing' }) { $file = Join-Path $script:Data $f.Name; [IO.File]::WriteAllText($file, "MZ$('.' * 200)$($f.Mark)"); $file }
        Open-Tab 'Browse'; Invoke-Element (Open-Menu 'AppInstallFiles'); Select-File $files[1]; [void](Wait-For { Find-Id 'Dialog' } 'the review'); Wait-Text 'Left out. It does not say how it works without a window*'
        Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'A file of an unknown kind can be approved.'; Click-Dialog 'CloseButton'
        Invoke-Element (Open-Menu 'AppInstallFiles'); Select-File $files[0]; [void](Wait-For { Find-Id 'Dialog' } 'the review'); Wait-Text 'It has no signature*'; Shot 'AppCenter-Files'
        Assert (-not (Get-Id 'PrimaryButton' (Get-Id 'Dialog')).Current.IsEnabled) 'An unsigned file can be approved without the tick.'; Approve-Risk; Wait-TextOf 'AppFileText' 'known.exe: Installed. This is the sandbox*'; Shot 'AppCenter-FilesDone'
    }
    }
    if ($Part -eq 'AppCollections') {
    Open-Page 'AppCenter'
    Step 'App Center: a collection is selected, changed and put back, and an own one saved and deleted' {
        Open-Tab 'Collections'; [void](Wait-For { Find-Name 'Select all of Competitive Gaming' 'Button' } 'the collections'); foreach ($name in 'Essentials', 'Competitive Gaming', 'Creator', 'Developer', 'Privacy') { [void](Get-Sure { Find-Name "Select all of $name" 'Button' } "the collection $name") }
        Shot 'AppCenter-Collections'; Invoke-Element (Get-Named 'Select all of Essentials' 'Button'); [void](Wait-For { (Get-TextOf 'AppReview') -match '\(([1-9]\d*)\)' } 'the selection'); $count = [int]([regex]::Match((Get-TextOf 'AppReview'), '\d+').Value)
        Open-Dialog (Get-Id 'AppSaveCollection'); Set-Text (Wait-For { Find-Id 'CollectionName' } 'the name') 'My PC'; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Name 'Select all of My PC' 'Button' } 'the new collection')
        Invoke-Element (Get-Named 'More for Essentials' 'Button'); Open-Dialog (Wait-For { Find-Id 'CollectionEdit' } 'Edit'); Switch-Element @(Get-All 'CheckBox' (Find-Id 'Dialog'))[0]; Shot 'AppCenter-Edit'; Click-Dialog 'PrimaryButton'; Wait-Text "$($count - 1) apps"; Wait-Text 'Changed by you'
        Invoke-Element (Get-Named 'More for Essentials' 'Button'); Invoke-Element (Wait-For { Find-Id 'CollectionReset' } 'the way back'); [void](Wait-For { -not (Find-Name 'Changed by you' 'Text') } 'the original')
        Invoke-Element (Get-Named 'More for My PC' 'Button'); Open-Dialog (Wait-For { Find-Id 'CollectionDelete' } 'Delete'); Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Find-Name 'Select all of My PC' 'Button') } 'the collection to go away'); Wait-Selected $count
    }
    Step 'App Center: extensions and official links lead to the right websites' {
        Open-Tab 'Browsers'; Search-App ''; [void](Wait-For { Find-Name 'Select Firefox' 'CheckBox' } 'the browsers'); Shot 'AppCenter-Browsers'; Search-App 'opera gx'; [void](Wait-For { Find-Name 'uBlock Origin* for Firefox' 'Hyperlink' } 'the extensions'); Shot 'AppCenter-Extensions'; Search-App ''
        Open-Tab 'Links'; [void](Wait-For { Find-Name 'Open the website of *' 'Hyperlink' } 'the links'); Shot 'AppCenter-Links'
    }
    }
    if ($Part -eq 'AppMissing') {
    Step 'App Center: without Windows Package Manager the list still works, and it says how to get it' {
        Open-Page 'AppCenter'; [void](Wait-For { Find-Id 'AppGetInstaller' } 'the help'); Wait-TextOf 'AppStatus' '*nothing can be installed*'; Shot 'AppCenter-Missing'
        Select-App 'Steam'; Wait-Selected 1; Invoke-Element (Get-Id 'AppReview'); Wait-Text 'Windows Package Manager is not ready'; Assert (-not (Find-Id 'Dialog')) 'A review opened.'
        Open-Tab 'Collections'; Invoke-Element (Wait-For { Find-Name 'Select all of Privacy' 'Button' } 'the collections'); Invoke-Element (Get-Id 'AppExport'); Wait-Text '* apps exported'; Invoke-Element (Get-Id 'AppLookAgain'); Start-Sleep 1; Assert ([bool](Find-Id 'AppGetInstaller')) 'The help is gone.'
        Open-Page 'Processor'; Open-Page 'Dashboard'
    }
    }
    if ($Part -eq 'AppClosing') {
    Step 'App Center: closing during an installation asks first, and then finishes only the running one' {
        Open-Page 'AppCenter'; Open-Tab 'Collections'; foreach ($name in 'Developer', 'Creator') { Invoke-Element (Wait-For { Find-Name "Select all of $name" 'Button' } $name) }; Open-Dialog (Get-Id 'AppReview'); Click-Dialog 'PrimaryButton'
        Wait-TextOf 'AppQueueText' '* finished'; [void]$script:App.CloseMainWindow(); [void](Wait-For { Find-Id 'Dialog' } 'the question'); Shot 'AppCenter-Closing'; Click-Dialog 'CloseButton'; Assert-Running
        $dialog = Wait-For { [void]$script:App.CloseMainWindow(); Start-Sleep -Milliseconds 400; Find-Id 'Dialog' } 'the question again'; $script:Stopped = $true; Invoke-Element (Get-Id 'PrimaryButton' $dialog); Assert ($script:App.WaitForExit(8000)) 'It did not close.'
        Assert ($script:App.ExitCode -eq 0) "Exit code $($script:App.ExitCode)"; $log = Get-Content (Get-ChildItem $script:Data -Recurse -Filter *.log | Select-Object -First 1).FullName -Raw
        $done = [regex]::Matches($log, ': Done').Count; Assert ($done -ge 1 -and $done -lt 14) "$done were installed."
    }
    }
    if ($Part -like 'Endurance*') {
    function Get-OtherHandles {
        $kinds = [HandleKinds]::Count($script:App.Id); $sum = ($kinds.Values | Measure-Object -Sum).Sum
        Assert ($kinds['Event'] -gt 0 -and $sum -gt 500) "The handles could not be counted: $sum."; $sum - $kinds['Event']
    }
    }
    if ($Part -eq 'EnduranceKeys') {
    # With the old memory manager of Windows it rose over all rounds, to about 415 MB, and with the segment heap it levels off after a few, see docs/BENCHMARKS.md. Only many rounds tell the two apart
    Step 'The pages of the menu are opened 26 times with the keyboard only, and memory levels off' {
        $w = $script:App.MainWindowHandle; [WindowShot]::AllKeysUp($w); Expand-Element (Get-Id 'GroupExpert'); Start-Sleep 1; (Get-Id 'GoHome').SetFocus(); Start-Sleep 1
        $down, $up, $enter = 40, 38, 13; $entries = 6 + 1 + $script:Pages['GroupExpert'].Count - 1   # the group itself is one, and Registry tools are only in the advanced view
        $rounds = foreach ($round in 1..26) {
            $sizes = foreach ($n in 1..($entries - 1)) { [void][WindowShot]::Key($w, $down); Start-Sleep -Milliseconds 60; if ($n -ne 6) { [void][WindowShot]::Key($w, $enter) }; Start-Sleep -Milliseconds 240; $script:App.Refresh(); [pscustomobject]@{ MB = [int]($script:App.PrivateMemorySize64 / 1MB); Handles = $script:App.HandleCount } }
            if ($round -eq 1) { $script:LastPage = @(Get-All 'ListItem' | Where-Object { $_.Cached.AutomationId -like 'Nav*' -and $_.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected })[0].Cached.AutomationId }
            foreach ($n in 1..($entries - 1)) { [void][WindowShot]::Key($w, $up); Start-Sleep -Milliseconds 40 }
            $all = $sizes.MB | Measure-Object -Minimum -Maximum; $open = $sizes.Handles | Measure-Object -Minimum -Maximum
            [pscustomobject]@{ Least = [int]$all.Minimum; Most = [int]$all.Maximum; Handles = [int]$open.Minimum; MostHandles = [int]$open.Maximum; Others = Get-OtherHandles }
        }
        "        In each round, lowest and highest: $(($rounds | ForEach-Object { "$($_.Least) to $($_.Most)" }) -join ', ') MB. The last page was $($script:LastPage)."
        "        Handles: $(($rounds | ForEach-Object { "$($_.Handles) to $($_.MostHandles)" }) -join ', ')."
        Assert ($script:LastPage -eq 'NavTools') 'The keys did not go through the whole menu.'
        # RemedyOS cleans up after every tenth page, so there are waves. What stays for good raises the lowest point of every round
        $grown = ($rounds[20..25].Least | Measure-Object -Average).Average - ($rounds[14..19].Least | Measure-Object -Average).Average; "        From rounds 15 to 20 to rounds 21 to 26 the lowest point changed by $([int]$grown) MB."
        $more = ($rounds[14..25].Handles | Measure-Object -Average).Average - ($rounds[3..13].Handles | Measure-Object -Average).Average; "        From rounds 4 to 14 to rounds 15 to 26 the lowest number of handles changed by $([int]$more)."
        "        Handles other than events: $($rounds.Others -join ', ')."
        # The first number has the events in it, which swing by hundreds. So its limit is wide, and still less than one event for each page
        Assert ($more -lt 150) 'The events keep growing.'; Assert ($rounds[25].Others - $rounds[3].Others -lt 40) 'The handles keep growing.'; Assert ($grown -lt 20) 'The memory keeps growing.'; Assert (($rounds.Most | Measure-Object -Maximum).Maximum -lt 400) 'It needs more memory than ever before.'
    }
    }
    if ($Part -in 'Endurance', 'Endurance2') {
    Step 'Every second page is opened four times, memory stays within its limit, and handles stop growing' {
        $pages = @(Get-PageIds)
        # Windows waits two seconds before each click, because a window on a hidden desktop cannot get the keyboard focus. So two parts share the pages
        $half = [int]($Part -eq 'Endurance2'); $mine = @(0..($pages.Count - 1) | Where-Object { $_ % 2 -eq $half } | ForEach-Object { $pages[$_] })
        $rounds = foreach ($round in 1..$(if ($env:REMEDYOS_ROUNDS) { [int]$env:REMEDYOS_ROUNDS } else { 4 })) {
            $sizes = foreach ($page in $mine) { Open-Page $page; $script:App.Refresh(); [pscustomobject]@{ MB = [int]($script:App.PrivateMemorySize64 / 1MB); Handles = $script:App.HandleCount } }
            Open-Page 'Dashboard'; Start-Sleep 2; $script:App.Refresh(); $all = $sizes.MB | Measure-Object -Minimum -Maximum; $open = $sizes.Handles | Measure-Object -Minimum -Maximum
            [pscustomobject]@{ MB = [int]$all.Minimum; Most = [int]$all.Maximum; Handles = [int]$open.Minimum; MostHandles = [int]$open.Maximum; Threads = $script:App.Threads.Count; Others = Get-OtherHandles }
        }
        Write-Output "        In each round: $(($rounds | ForEach-Object { "$($_.MB) to $($_.Most) MB, $($_.Handles) to $($_.MostHandles) handles, $($_.Threads) threads" }) -join '; ')"
        # Pages that were left keep events until the next cleanup, and their number swings by hundreds without a trend, also over 14 rounds. All other kinds stay within 20
        Write-Output "        Handles other than events: $($rounds.Others -join ', ')."
        # Whether memory levels off takes more rounds to see. EnduranceKeys looks at that, without a program that reads the window. With one, as here, it goes up slowly: docs/BENCHMARKS.md
        Assert (($rounds.Most | Measure-Object -Maximum).Maximum -lt 400) 'It needs more memory than ever before.'; Assert ($rounds[3].Others - $rounds[1].Others -lt 40) 'The handles keep growing.'
    }
    }
}
finally { Complete-Test }
