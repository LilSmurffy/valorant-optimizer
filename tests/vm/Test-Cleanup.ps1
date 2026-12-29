<#
.SYNOPSIS
  Cleans up a real Windows with RemedyOS, looks at every change with Windows' own tools, puts everything back, and compares with before.
.DESCRIPTION
  Also checks that a scan only reads, that nothing happens without the approval of exactly this list, that nothing outside of the list
  changes, and that a cleanup which was cut off can be put back. Asks Windows Update for graphics drivers, and installs none.
  Only on the throwaway PCs of GitHub.
.PARAMETER Cli
  remedyos-cli.exe of the build to test.
#>
param([Parameter(Mandatory)][string]$Cli)
. (Join-Path $PSScriptRoot 'VmKit.ps1')
$tweaks = @{}; foreach ($t in (Get-Content (Join-Path $script:Project 'src\RemedyOs.Optimization\catalog.json') -Raw -Encoding utf8 | ConvertFrom-Json).tweaks) { $tweaks[$t.id] = $t }
$rules = @{}; foreach ($r in (Get-Content (Join-Path $script:Project 'src\RemedyOs.Optimization\Cleanup\cleanup.json') -Raw -Encoding utf8 | ConvertFrom-Json).rules) { $rules[$r.id] = $r }
$settings = @(foreach ($r in $rules.Values | Where-Object kind -EQ 'Setting') { foreach ($v in $tweaks[$r.tweak].registry) { [pscustomobject]@{ Rule = $r.id; Path = $v.path; Name = $v.name; Change = $v } } })

# What Windows says, without RemedyOS: a name and a state for everything that a cleanup could touch, and for everything next to it
function Get-Everything {
    $all = @{}
    foreach ($v in $settings) { $all["value $($v.Path)\$($v.Name)"] = Read-Value $v.Path $v.Name }
    # Windows gives the services of a signed-in user a number at the end, which is another one after every sign-in
    # BITS sets its own start mode, depending on whether it has something to download. The step about it shows that
    foreach ($s in Get-CimInstance Win32_Service | Where-Object { $_.Name -notmatch '_[0-9a-f]{4,}$' -and $_.Name -ne 'BITS' }) { $all["service $($s.Name)"] = $s.StartMode }
    foreach ($t in Get-ScheduledTask) { $all["task $($t.TaskPath)$($t.TaskName)"] = "$($t.Settings.Enabled)" }
    foreach ($a in Get-AppxPackage) { $all["$(if ($a.IsFramework) { 'framework' } else { 'app' }) $($a.PackageFamilyName)"] = 'installed' }
    foreach ($a in Get-AppxProvisionedPackage -Online) { $all["for new accounts $($a.DisplayName)"] = 'there' }
    foreach ($f in Get-WindowsOptionalFeature -Online) { $all["feature $($f.FeatureName)"] = "$($f.State)" }
    foreach ($key in 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32') {
        if ($k = Get-Item $key -ErrorAction SilentlyContinue) { foreach ($n in $k.GetValueNames()) {
            # No value and this one both mean "on". Windows writes it when somebody switches a program on again
            $text = @($k.GetValue($n)) -join ' '; if ($key -notlike '*StartupApproved*' -or $text -notmatch '^[26]( 0)+$') { $all["startup $key\$n"] = $text } } } }
    $all
}
# Windows writes down who changed the start mode of a service. RemedyOS runs as the signed-in user here, so what the system itself did is not from RemedyOS
$started = Get-Date; $script:ByWindows = @{}
function Test-ByWindows([string]$Service) {
    $last = Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Service Control Manager'; Id = 7040; StartTime = $started } -ErrorAction SilentlyContinue | Where-Object { $_.Properties[3].Value -eq $Service } | Sort-Object TimeCreated | Select-Object -Last 1
    if ($last -and "$($last.UserId)" -eq 'S-1-5-18') { $script:ByWindows[$Service] = "$($last.Properties[1].Value) -> $($last.Properties[2].Value)"; $true } else { $false }
}
# The same for tasks. Their log is off by default, and this PC is thrown away
wevtutil.exe set-log Microsoft-Windows-TaskScheduler/Operational /enabled:true
function Test-TaskByWindows([string]$Task) {
    $last = Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-TaskScheduler/Operational'; Id = 106, 140, 141, 142; StartTime = $started } -ErrorAction SilentlyContinue | Where-Object { $_.Properties[0].Value -eq $Task } | Sort-Object TimeCreated | Select-Object -Last 1
    # Some tasks switch themselves off when they are done, and Windows writes that down in the name of whoever is signed in: started (200), switched off (142), ended (201)
    if ($last.Id -eq 142) {
        $run = @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-TaskScheduler/Operational'; Id = 200, 201; StartTime = $started } -ErrorAction SilentlyContinue | Where-Object { $_.Properties[0].Value -eq $Task })
        if (($run | Where-Object { $_.Id -eq 200 -and $_.RecordId -lt $last.RecordId -and ($last.TimeCreated - $_.TimeCreated).TotalSeconds -lt 60 }) -and ($run | Where-Object { $_.Id -eq 201 -and $_.RecordId -gt $last.RecordId })) { $script:ByWindows[$Task] = 'switched itself off while it ran'; return $true }
    }
    $who = if ($last) { "$($last.Properties[1].Value)" } else { '' }
    if ($who -match '^(S-1-5-18|.*\\SYSTEM|.*\$)$') { $script:ByWindows[$Task] = "changed by $who"; return $true }
    $script:Log = @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-TaskScheduler/Operational'; StartTime = $started } -ErrorAction SilentlyContinue | Where-Object { "$($_.Message)" -like "*$Task*" } | Select-Object -First 6 | ForEach-Object { "$($_.TimeCreated.ToString('HH:mm:ss')) $($_.Id) $(@($_.Properties | ForEach-Object Value) -join ' | ')" }); Write-Host "        Windows' log about $Task`: $(if ($script:Log) { $script:Log -join '; ' } else { 'nothing' })"
    $false
}
# Windows also installs apps by itself in the first minutes of a new PC. Its log names the service that asked for it. Never for an app that RemedyOS has a rule for
$ruled = @($rules.Values | Where-Object kind -EQ 'App' | ForEach-Object { $_.targets })
function Test-AppByWindows([string]$Family) {
    $name = $Family -replace '_[^_]+$'
    if ($Family -in $ruled) { return $false }
    $last = Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-AppXDeploymentServer/Operational'; Id = 607; StartTime = $started } -ErrorAction SilentlyContinue | Where-Object { "$($_.Properties[1].Value)" -like "${name}_*" } | Select-Object -First 1
    if ($last -and "$($last.Properties[3].Value)" -match '^svchost\.exe,(InstallService|wuauserv|AppReadiness)$') { $script:ByWindows[$Family] = "installed by $($last.Properties[3].Value) at $($last.TimeCreated.ToString('HH:mm:ss'))"; return $true }
    $log = @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-AppXDeploymentServer/Operational'; StartTime = $started } -ErrorAction SilentlyContinue | Where-Object { "$($_.Message)" -like "*${name}_*" } | Sort-Object TimeCreated | Select-Object -First 8 | ForEach-Object { "$($_.TimeCreated.ToString('HH:mm:ss')) $($_.Id) $(@($_.Properties | ForEach-Object Value) -join ' | ')" }); Write-Host "        Windows' log about $Family`: $(if ($log) { $log -join '; ' } else { 'nothing' })"
    $false
}
function Compare-Everything($Before, $Now) { @(@($Before.Keys) + @($Now.Keys) | Sort-Object -Unique | Where-Object { $Before[$_] -ne $Now[$_] -and -not ($_ -match '^(app|framework) ' -and -not $Before[$_] -and (Test-AppByWindows ($_ -replace '^\w+ '))) -and -not ($_ -like 'service *' -and (Test-ByWindows $_.Substring(8))) -and -not ($_ -like 'task *' -and (Test-TaskByWindows $_.Substring(5))) }) }
function Show([string[]]$Keys, $Before, $Now) { ($Keys | Select-Object -First 12 | ForEach-Object { "$_ was '$($Before[$_])' and is '$($Now[$_])'" }) -join '; ' }
function Get-Plan([string[]]$Options) { Invoke-Cli $Cli (@('cleanup') + $Options) }
# The names in this list that Windows uses for what a line of the plan changes
function Get-Touched($Lines) {
    foreach ($l in $Lines) { switch ($l.Kind) {
        'Setting' { $settings | Where-Object Rule -EQ $l.Id | ForEach-Object { "value $($_.Path)\$($_.Name)" } }
        'Service' { $l.Steps | ForEach-Object { "service $($_.Target)" } }
        'Task' { $l.Steps | ForEach-Object { "task $($_.Target)" } }
        # The service of Work Folders is a part of the feature, and comes and goes with it
        'Feature' { $l.Steps | ForEach-Object { "feature $($_.Target)" }; if ($l.Id -eq 'feature.work-folders') { 'service workfolderssvc' } }
        'App' { $l.Steps | ForEach-Object { "app $($_.Target)" } }
        'Startup' { 'startup *' } } }
}
# Everything the tool writes, also what it writes as an error, which Windows PowerShell would stop at
function Read-Output([string[]]$Options) { $ErrorActionPreference = 'Continue'; $text = (& $Cli @Options 2>&1 | ForEach-Object { "$_" }) -join "`n"; $script:Code = $LASTEXITCODE; $text }
# Refused means: an exit code other than 0, and nothing is different in Windows
function Test-Refused([string]$Why, [string[]]$Options) {
    $text = Read-Output (@('cleanup') + $Options + '--json'); Assert ($script:Code -ne 0) "It was not refused: $Why. It wrote: $text"
    "        refused, $Why`: $($text.Substring(0, [Math]::Min(150, $text.Length)))"
}

# These PCs start none of the known programs at sign-in. So there is the entry that Edge makes on a PC in use, and one that only calls itself Steam
$run = 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'; $starter = 'MicrosoftEdgeAutoLaunch_0123456789ABCDEF'; $edge = Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'
if (-not (Test-Path $run)) { [void](New-Item $run -Force) }
Set-ItemProperty $run 'Steam' "`"C:\Program Files (x86)\Steam\steam.exe`" -silent"; if (Test-Path $edge) { Set-ItemProperty $run $starter "`"$edge`" --no-startup-window --win-session-start" }
# The longest list, for somebody who also does without OneDrive and Work Folders
$base = @('--preset', 'Minimal', '--without', 'OneDrive')
# A throwaway PC has these set already by the people who made it. A normal one shows tips
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications' 1 -Type DWord

Step 'Without RemedyOS: Windows changes the start mode of BITS by itself, so it is not compared' {
    function Get-Bits { (Get-CimInstance Win32_Service -Filter "Name='BITS'").StartMode }
    $modes = @(Get-Bits); $job = Start-BitsTransfer -Source 'https://www.microsoft.com/robots.txt' -Destination (Join-Path $env:RUNNER_TEMP 'bits.txt') -Asynchronous -Suspended; Start-Sleep 3; $modes += Get-Bits; Remove-BitsTransfer $job; Start-Sleep 3; $modes += Get-Bits
    "        first $($modes[0]), with a job that waits $($modes[1]), without it $($modes[2])"
}
# Windows finishes a few things of its own when somebody asks for its features, tasks and apps for the first time
Step 'Without RemedyOS: what Windows changes by itself between two looks' {
    $first = Get-Everything; Start-Sleep 30; $script:Before = Get-Everything
    $own = @(@($first.Keys) + @($script:Before.Keys) | Sort-Object -Unique | Where-Object { $first[$_] -ne $script:Before[$_] }); "        $(if ($own) { Show $own $first $script:Before } else { 'nothing' })"
}
$before = $script:Before; "  $($before.Count) states of Windows are compared before and after."
Step 'A scan and a list only read' {
    $script:Plan = Get-Plan $base; $p = $script:Plan; $now = Get-Everything; $different = Compare-Everything $before $now; Assert (-not $different) "Different after a scan: $(Show $different $before $now)"
    "        $($p.Windows), $($p.Standing). $($p.Problem)"; foreach ($n in $p.Unread.PSObject.Properties) { "        not read: $($n.Name): $($n.Value)" }
    "        $(($p.Lines | Group-Object Kind | Sort-Object Name | ForEach-Object { "$($_.Name): $(($_.Group | Group-Object State | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', ')" }) -join '; ')"
    Assert (@($p.Lines).Count -eq $rules.Count) "The list has $(@($p.Lines).Count) lines for $($rules.Count) rules."
}
Step 'Nothing happens without the approval of exactly this list' {
    # With an empty list there is nothing to refuse, which is the case on a Windows without rules
    if ($script:Plan.Standing -eq 'Known') { Test-Refused 'without an approval' ($base + '--apply'); Test-Refused 'with a wrong code' ($base + @('--apply', '--approve', ('0' * 64))); Test-Refused 'with the code of another list' @('--preset', 'Essentials', '--include', 'setting.no-advertising-id', '--apply', '--approve', $script:Plan.Code) }
    Test-Refused 'something that no rule knows' @('--include', 'service.windefend', '--apply', '--approve', $script:Plan.Code)
    $now = Get-Everything; $different = Compare-Everything $before $now; Assert (-not $different) "Different although it was refused: $(Show $different $before $now)"
}
if ($script:Plan.Standing -ne 'Known') {
    # The servers of GitHub, and every other Windows that nobody reviewed the rules for
    Step "This Windows is none of the six that the rules know, so nothing can be selected: $($script:Plan.Standing)" {
        $ready = @($script:Plan.Lines | Where-Object Eligibility -EQ 'Ready'); Assert (-not $ready) "Ready although nobody reviewed it here: $($ready.Id -join ', ')"; Assert $script:Plan.Problem 'It does not say why.'
        $all = Get-Plan ($base + @('--include', (@($script:Plan.Lines).Id -join ','))); Assert (@($all.Lines | Where-Object State -EQ 'Selected').Count -eq 0) 'Something was selected by hand.'
        $done = Get-Plan ($base + @('--include', (@($script:Plan.Lines).Id -join ','), '--apply', '--approve', $all.Code, '--accept-data-loss')); Assert (-not $done.Results) 'Something was changed.'
        $now = Get-Everything; $different = Compare-Everything $before $now; Assert (-not $different) "Different: $(Show $different $before $now)"
    }
} else {
$can = @($script:Plan.Lines | Where-Object { $_.Eligibility -eq 'Ready' -and $_.Kind -ne 'App' -and $_.State -ne 'Keep' }); $script:Options = $base + @(if ($can) { '--include'; ($can.Id -join ',') })
Step 'A program that only calls itself Steam is left alone' { $steam = $script:Plan.Lines | Where-Object Id -EQ 'start.steam'; Assert ($steam.Eligibility -eq 'Unverified') "It says $($steam.Eligibility): $($steam.Reason)"; "        $($steam.Reason)" }
Step "Everything that can be put back is changed, $($can.Count) lines: $(($can | Group-Object Kind | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', ')" {
    Assert ($can.Count -ge 10) 'There is too little to change for a real test.'
    $list = Get-Plan $script:Options; Assert (-not $list.LosesData) 'The list would lose data.'; $done = Get-Plan ($script:Options + '--apply', '--approve', $list.Code); $script:Done = $done
    $bad = @($done.Results | Where-Object { $_.Kind -notin 'Changed', 'AlreadyFine' }); Assert (-not $bad) "Not done: $(($bad | ForEach-Object { "$($_.Id): $($_.Kind) $($_.Detail)" }) -join '; ')"
    "        $($list.Action). $(@($done.Results | Where-Object Finishes).Count) of $(@($done.Results).Count) steps take full effect after a restart."
}
Step 'Windows says the same, value by value' {
    $now = Get-Everything; $wrong = @(); $checked = 0
    foreach ($v in $settings | Where-Object Rule -In $can.Id) { $checked++; $is = $now["value $($v.Path)\$($v.Name)"]; $fine = @(@($v.Change.value) + @(if ($v.Change.PSObject.Properties['accept']) { $v.Change.accept }) | ForEach-Object { "$($v.Change.kind): $_" }); if ($is -notin $fine) { $wrong += "$($v.Rule): $($v.Name) is '$is' instead of '$($fine[0])'" } }
    foreach ($l in $can | Where-Object Kind -In 'Service', 'Task', 'Feature') { foreach ($s in $l.Steps) { $checked++
        $is, $fine = switch ($l.Kind) { 'Service' { $now["service $($s.Target)"], @($(if ($s.Proposed -eq 'Disabled') { 'Disabled' } else { 'Manual' })) } 'Task' { $now["task $($s.Target)"], @('False') } 'Feature' { $now["feature $($s.Target)"], @('Disabled', 'DisablePending', 'DisabledWithPayloadRemoved') } }
        if ($is -notin $fine) { $wrong += "$($l.Id): $($s.Target) is '$is' instead of '$($fine[0])'" } } }
    if ('start.edge' -in $can.Id) { $checked++; $state = (Get-Item 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -ErrorAction SilentlyContinue).GetValue($starter); if (-not $state -or $state[0] % 2 -eq 0) { $wrong += 'start.edge is still on' }; if (-not (Get-ItemProperty $run).$starter) { $wrong += 'start.edge was deleted instead of switched off' } }
    Assert (-not $wrong) "$($wrong.Count) of $checked are wrong: $($wrong -join '; ')"; "        $checked states are as the list said."
    $touched = @(Get-Touched $can); $other = @(Compare-Everything $before $now | Where-Object { $k = $_; -not ($touched | Where-Object { $k -like $_ }) }); Assert (-not $other) "Not in the list and different: $(Show $other $before $now)"
    foreach ($name in 'WinDefend', 'mpssvc', 'wuauserv', 'CryptSvc', 'WlanSvc', 'BthServ', 'Audiosrv', 'XblAuthManager', 'XblGameSave', 'Schedule', 'TrustedInstaller') { if ($before.ContainsKey("service $name")) { Assert ($now["service $name"] -eq $before["service $name"]) "$name was changed." } }; Assert ((Get-CimInstance Win32_Service -Filter "Name='BITS'").StartMode -ne 'Disabled') 'BITS was switched off.'
}
Step 'A second scan finds nothing of it again' {
    $again = @((Get-Plan $script:Options).Lines | Where-Object { $_.Id -in $can.Id -and $_.State -ne 'AlreadySet' }); Assert (-not $again) "Still in the list: $(($again | ForEach-Object { "$($_.Id): $($_.State) $($_.Reason)" }) -join '; ')"
}
Step 'Everything goes back' {
    [void](Invoke-Cli $Cli @('restore', '--all', '--yes')); $now = Get-Everything
    # A feature of Windows that waits for a restart says so
    $left = @(Compare-Everything $before $now | Where-Object { -not ($_ -like 'feature *' -and "$($now[$_])" -eq @{ Enabled = 'EnablePending'; Disabled = 'DisablePending' }["$($before[$_])"]) })
    Assert (-not $left) "$($left.Count) did not go back: $(Show $left $before $now)"
}
Step 'A cleanup that is cut off is noticed, and goes back as well' {
    $hits = 0; $clock = [Diagnostics.Stopwatch]::StartNew(); $list = @('--preset', 'Custom', '--include', (@($can | Where-Object Kind -EQ 'Setting').Id -join ','))
    for ($try = 0; $try -lt 12 -and $hits -lt 3 -and $clock.Elapsed.TotalMinutes -lt 3; $try++) {
        $code = (Get-Plan $list).Code; $process = Start-Process $Cli -ArgumentList (@('cleanup') + $list + '--apply', '--approve', $code) -PassThru -WindowStyle Hidden; [void]$process.Handle; $wait = [Diagnostics.Stopwatch]::StartNew(); $mine = $settings | Where-Object Rule -In $can.Id
        while (-not $process.HasExited -and $wait.Elapsed.TotalSeconds -lt 60) { if (@($mine | Where-Object { (Read-Value $_.Path $_.Name) -ne $before["value $($_.Path)\$($_.Name)"] }).Count) { break } }
        Start-Sleep -Milliseconds (20 * $try); if (-not $process.HasExited) { $process.Kill() }; [void]$process.WaitForExit(5000); $changed = @($mine | Where-Object { (Read-Value $_.Path $_.Name) -ne $before["value $($_.Path)\$($_.Name)"] }).Count
        $told = Read-Output (@('cleanup') + $list); $noticed = $told -like '*was interrupted*'; "        ended after $([int]$wait.Elapsed.TotalMilliseconds) ms: $changed values were changed, exit code $($process.ExitCode), noticed: $noticed"
        if ($process.ExitCode -ne 0 -and $changed) { $hits++; Assert $noticed "The next start did not say that the last one was cut off: $($told.Substring(0, [Math]::Min(300, $told.Length)))" }
        [void](Invoke-Cli $Cli @('restore', '--all', '--yes')); $left = @($mine | Where-Object { (Read-Value $_.Path $_.Name) -ne $before["value $($_.Path)\$($_.Name)"] }); Assert (-not $left) "Try ${try}: did not go back: $($left.Name -join ', ')"
    }
    Assert ($hits -ge 1) "It was never cut off in the middle ($try tries)."
}
$app = $script:Plan.Lines | Where-Object { $_.Kind -eq 'App' -and $_.Eligibility -eq 'Ready' -and @($_.Steps).Count -eq 1 } | Select-Object -First 1
if (-not $app) { '  skip  This Windows has none of the apps that a rule knows, so none was uninstalled.' } else {
Step "An app is uninstalled for this account, and stays there for new accounts: $($app.Name)" {
    $family = $app.Steps[0].Target; $was = Get-Everything; $list = @('--preset', 'Custom', '--include', $app.Id); $code = (Get-Plan $list).Code
    Test-Refused 'data would be lost and nobody agreed' ($list + '--apply', '--approve', $code); Assert (Get-AppxPackage | Where-Object PackageFamilyName -EQ $family) 'It is gone although it was refused.'
    $done = Get-Plan ($list + '--apply', '--approve', $code, '--accept-data-loss'); Assert (@($done.Results | Where-Object Kind -EQ 'Changed').Count -eq 1) "It says: $(($done.Results | ForEach-Object { "$($_.Kind) $($_.Detail)" }) -join '; ')"
    $now = Get-Everything; Assert (-not (Get-AppxPackage | Where-Object PackageFamilyName -EQ $family)) 'Windows still has it.'; $other = @(Compare-Everything $was $now | Where-Object { $_ -ne "app $family" }); Assert (-not $other) "More than the app is different: $(Show $other $was $now)"
    Assert (@((Get-Plan $list).Lines | Where-Object { $_.Id -eq $app.Id -and $_.Eligibility -eq 'NotInstalled' }).Count -eq 1) 'RemedyOS still sees it.'
}
Step 'The app is installed again, from the files that Windows keeps for new accounts' {
    $family = $app.Steps[0].Target; $back = Invoke-Cli $Cli @('restore', '--app', $family, '--yes'); "        $($back.Kind): $($back.Detail)"; $here = [bool](Get-AppxPackage | Where-Object PackageFamilyName -EQ $family)
    # Without those files only the store has it. RemedyOS has to say that then, and must not claim that it is back
    Assert ($here -eq ($back.Kind -eq 'Changed')) "RemedyOS says $($back.Kind), and in Windows it is $(if ($here) { 'there' } else { 'not there' })."
    # Windows brings the shared parts along that the app needs
    if ($here) { $now = Get-Everything; $different = @(Compare-Everything $before $now | Where-Object { -not ($_ -like 'framework *' -and -not $before[$_]) }); "        with it came: $((Compare-Everything $before $now | Where-Object { $_ -like 'framework *' }) -join ', ')"; Assert (-not $different) "Different from before: $(Show $different $before $now)" } else { Assert ($back.Detail -like '*Store*') 'It does not name the store.' }
}
}
}
Step 'Windows Update is asked for graphics drivers, and none is installed' {
    function Get-Drivers { @(Get-CimInstance Win32_PnPSignedDriver | Where-Object DeviceName | ForEach-Object { "$($_.DeviceID) $($_.DriverVersion) $($_.InfName)" } | Sort-Object) -join "`n" }
    $was = Get-Drivers; $d = Invoke-Cli $Cli @('drivers', '--check'); foreach ($a in $d.Adapters) { "        $($a.Name): $($a.Provider) $($a.Version), $($a.Inf), $($a.Kind)" }; "        Windows Update: $($d.WindowsUpdate.Status), $($d.WindowsUpdate.Text) $(@($d.WindowsUpdate.Offers).Count) offers."
    Assert ($d.WindowsUpdate.Status -in 'Offer', 'NoOffer', 'Offline', 'Managed', 'Unsupported', 'Unavailable') "It says '$($d.WindowsUpdate.Status)'."; Assert ((Get-Drivers) -eq $was) 'A driver was installed.'
}
"`n  Changed by Windows itself meanwhile, by its own logs: $(if ($script:ByWindows.Count) { ($script:ByWindows.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" }) -join ', ' } else { 'none' })."
Complete-Test
