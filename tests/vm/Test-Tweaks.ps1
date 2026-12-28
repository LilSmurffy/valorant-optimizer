<#
.SYNOPSIS
  Applies the tweaks to a real Windows, reads every value back without RemedyOS, restores them, and compares with before.
.DESCRIPTION
  Also ends RemedyOS in the middle of a change, as a power cut would, and checks that the originals still come back.
  Only on the throwaway PCs of GitHub.
.PARAMETER Cli
  remedyos-cli.exe of the build to test.
#>
param([Parameter(Mandatory)][string]$Cli)
. (Join-Path $PSScriptRoot 'VmKit.ps1')
$catalog = (Get-Content (Join-Path $script:Project 'src\RemedyOs.Optimization\catalog.json') -Raw -Encoding utf8 | ConvertFrom-Json).tweaks
$values = @($catalog | Where-Object { $_.PSObject.Properties['registry'] -and -not $_.perGame } | ForEach-Object { $t = $_; $t.registry | ForEach-Object { [pscustomobject]@{ Id = $t.id; Path = $_.path; Name = $_.name; Change = $_ } } })
$power = @($catalog | Where-Object { $_.PSObject.Properties['power'] } | ForEach-Object { $t = $_; $t.power | ForEach-Object { [pscustomobject]@{ Id = $t.id; Change = $_ } } })

function Get-Status { (Invoke-Cli $Cli @('status')).Tweaks }
function Get-Fine($Value) { @($Value.value) + @(if ($Value.PSObject.Properties['accept']) { $Value.accept }) }
# Some values are right already on these PCs, and then there is nothing to try. So they get another value first, as a PC with other habits has
foreach ($id in @(Get-Status | Where-Object Condition -EQ 'AlreadySet' | ForEach-Object Id)) {
    $registry = @($values | Where-Object { $_.Id -eq $id -and $_.Change.kind -in 'DWord', 'String' }); $settings = @($power | Where-Object Id -EQ $id)
    foreach ($v in $registry) {
        $other = 0..9 | Where-Object { "$_" -notin (Get-Fine $v.Change) } | Select-Object -First 1; $key = "Registry::$($v.Path -replace '^HKLM', 'HKEY_LOCAL_MACHINE' -replace '^HKCU', 'HKEY_CURRENT_USER')"
        if (-not (Test-Path $key)) { [void](New-Item $key -Force) }; Set-ItemProperty $key $v.Name $other -Type $v.Change.kind
    }
    foreach ($p in $settings) {
        $other = switch ($p.Change.setting) { '29f6c1db-86da-48c5-9fdb-f2b67b1f44da' { 36000 } '36687f9e-e3a5-4dbf-b1dc-15eb381c6863' { 50 } '36687f9e-e3a5-4dbf-b1dc-15eb381c6864' { 50 } default { 1 } }   # seconds, percent, a number from a list
        cmd.exe /c "powercfg.exe /setacvalueindex scheme_current $($p.Change.subgroup) $($p.Change.setting) $other 2>nul"   # not every PC has every setting
    }
    if ($settings) { powercfg.exe /setactive scheme_current }
    "  set to something else first: $id"
}
# RemedyOS works in a copy of the power plan. The plan of the user has to stay exactly as it was, also while tweaks are applied
$plan = Get-ActivePlan; function Get-OwnPlan { (powercfg.exe /qh $script:plan) -join "`n" }; $own = Get-OwnPlan
Assert ($own.Length -gt 1000) 'The power plan of this PC could not be read.'

function Get-Everything {
    $all = [ordered]@{ 'active plan' = Get-ActivePlan; plans = (Get-Plans) -join ' ' }
    foreach ($v in $values) { $all["$($v.Path)\$($v.Name)"] = Read-Value $v.Path $v.Name }
    $all
}
function Compare-Everything($Before, $Now) { @($Before.Keys | Where-Object { $Before[$_] -ne $Now[$_] } | ForEach-Object { "$_ was '$($Before[$_])' and is '$($Now[$_])'" }) }
# Compares what is in Windows with the catalog, not with what RemedyOS says about it
function Test-Applied([string[]]$Ids) {
    $wrong = @(); $checked = 0
    foreach ($v in $values | Where-Object { $_.Id -in $Ids }) {
        $is = Read-Value $v.Path $v.Name; $c = $v.Change; $checked++
        if ($c.PSObject.Properties['bits'] -or $c.PSObject.Properties['merge']) { if ($is -eq 'not set') { $wrong += "$($v.Id): $($v.Name) is not set" }; continue }
        $fine = @($c.value) + @(if ($c.PSObject.Properties['accept']) { $c.accept }) | ForEach-Object { "$($c.kind): $_" }
        if ($is -notin $fine -and -not ($is -eq 'not set' -and $c.PSObject.Properties['missingIsOk'] -and $c.missingIsOk)) { $wrong += "$($v.Id): $($v.Name) is '$is' instead of '$($fine[0])'" }
    }
    $plan = Get-ActivePlan
    foreach ($p in $power | Where-Object { $_.Id -in $Ids }) {
        $is = Read-Power $plan $p.Change.subgroup $p.Change.setting; if (-not $is) { continue }   # this PC does not have the setting
        $now = if ($p.Change.PSObject.Properties['onBattery'] -and $p.Change.onBattery) { $is.Battery } else { $is.PluggedIn }; $checked++
        $how = if ($p.Change.PSObject.Properties['fine']) { $p.Change.fine } else { 'Exact' }
        if ($now -ne $p.Change.value -and -not ($how -eq 'Lower' -and $now -gt 0 -and $now -lt $p.Change.value) -and -not ($how -eq 'Higher' -and $now -gt $p.Change.value)) { $wrong += "$($p.Id): $($p.Change.label) is $now instead of $($p.Change.value)" }
    }
    if ($wrong) { throw "$($wrong.Count) of $checked values are wrong: $($wrong -join '; ')" }
    $checked
}
$before = Get-Everything
$status = @(Get-Status); $open = @($status | Where-Object Condition -EQ 'Available' | ForEach-Object Id | Where-Object { $_ -notlike '*@*' })
"This PC: $((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version), $($env:PROCESSOR_ARCHITECTURE). $($status.Count) tweaks: $(($status | Group-Object Condition | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', ')."
"  applied here: $(($status | Where-Object Condition -EQ 'Available').Id -join ' ')"
foreach ($s in $status | Where-Object Condition -EQ 'NotApplicable') { "  not here: $($s.Id): $($s.Reason)" }
# Windows Server 2022 is older than several of the settings
Assert ($open.Count -ge $(if ([Environment]::OSVersion.Version.Build -ge 26100) { 50 } else { 45 })) "Only $($open.Count) tweaks can be tried here."; Assert (-not ($status | Where-Object Condition -EQ 'AlreadySet')) "Still set already: $(($status | Where-Object Condition -EQ 'AlreadySet').Id -join ', ')"

# Those that exclude each other need a round of their own
$rounds = @(); $left = $open
while ($left) {
    $round = @(); foreach ($id in $left) { $not = @(($catalog | Where-Object id -EQ $id).conflictsWith) + @($catalog | Where-Object { $_.PSObject.Properties['conflictsWith'] -and $id -in $_.conflictsWith } | ForEach-Object id); if (-not ($round | Where-Object { $_ -in $not })) { $round += $id } }
    $rounds += , $round; $left = @($left | Where-Object { $_ -notin $round })
}
$n = 0
foreach ($round in $rounds) {
    $n++
    Step "Round ${n}: $($round.Count) tweaks applied, read back from Windows, and restored" {
        $done = @(Invoke-Cli $Cli @('apply', '--id', ($round -join ','), '--yes'))
        $bad = @($done | Where-Object { $_.Kind -notin 'Changed', 'AlreadyFine' }); Assert (-not $bad) "Not applied: $(($bad | ForEach-Object { "$($_.Id): $($_.Kind) $($_.Detail)" }) -join '; ')"
        $changed = Compare-Everything $before (Get-Everything)
        "        $(Test-Applied $round) values are as the catalog says. Different from before: $(@($changed | Where-Object { $_ -like 'HK*' }).Count) registry values$(if ($changed -like 'active plan was*') { ', and the active power plan' })"
        Assert ($changed.Count -gt 0) 'Nothing changed in Windows.'; Assert ((Get-OwnPlan) -eq $own) 'The own power plan of the user was changed.'
        $now = @(Get-Status | Where-Object { $_.Id -in $round -and $_.Condition -ne 'Applied' }); Assert (-not $now) "RemedyOS does not see them as applied: $($now.Id -join ', ')"
        [void](Invoke-Cli $Cli @('restore', '--all', '--yes'))
        $left = Compare-Everything $before (Get-Everything); Assert (-not $left) "$($left.Count) values did not go back: $($left -join '; ')"; Assert ((Get-OwnPlan) -eq $own) 'The own power plan of the user is not as before.'
    }
}
Step 'One tweak goes back alone, and the others stay' {
    $two = @($rounds[0] | Where-Object { $_ -in $values.Id } | Select-Object -First 2)
    [void](Invoke-Cli $Cli @('apply', '--id', ($two -join ','), '--yes')); [void](Invoke-Cli $Cli @('restore', '--id', $two[0], '--yes')); [void](Test-Applied $two[1])
    foreach ($v in $values | Where-Object Id -EQ $two[0]) { $key = "$($v.Path)\$($v.Name)"; Assert ((Read-Value $v.Path $v.Name) -eq $before[$key]) "$key did not go back." }
    [void](Invoke-Cli $Cli @('restore', '--all', '--yes'))
}
Step 'RemedyOS is ended in the middle of a change, and the originals still come back' {
    # The registry of a PC without these keys goes back as well: what was not there is gone again
    $hits = 0; $longest = 0; $clock = [Diagnostics.Stopwatch]::StartNew()
    for ($try = 0; $try -lt 40 -and $hits -lt 4 -and $clock.Elapsed.TotalMinutes -lt 4; $try++) {
        $process = Start-Process $Cli -ArgumentList 'apply', '--id', ($rounds[0] -join ','), '--yes' -PassThru -WindowStyle Hidden; [void]$process.Handle
        $first = $values | Where-Object { $_.Id -in $rounds[0] }; $wait = [Diagnostics.Stopwatch]::StartNew()
        # Ends it as soon as the first values are there, a little later on every try
        while (-not $process.HasExited -and $wait.Elapsed.TotalSeconds -lt 30) { if (@($first | Where-Object { (Read-Value $_.Path $_.Name) -ne $before["$($_.Path)\$($_.Name)"] }).Count) { break } }
        Start-Sleep -Milliseconds (15 * $try); if (-not $process.HasExited) { $process.Kill() }; [void]$process.WaitForExit(5000)
        $changed = (Compare-Everything $before (Get-Everything)).Count; $longest = [Math]::Max($longest, $changed)
        $waiting = @(Get-Status | Where-Object Condition -EQ 'Interrupted'); if ($process.ExitCode -ne 0 -and $changed) { $hits++ }
        "        ended after $([int]$wait.Elapsed.TotalMilliseconds) ms: $changed values were changed, $($waiting.Count) tweaks shown as interrupted, exit code $($process.ExitCode)"
        [void](Invoke-Cli $Cli @('restore', '--all', '--yes'))
        $left = Compare-Everything $before (Get-Everything); Assert (-not $left) "Try ${try}: $($left.Count) values did not go back: $($left -join '; ')"
    }
    Assert ($hits -ge 1) "It was never ended in the middle ($try tries, at most $longest values)."
}
Step 'Every saved original can go back, and nothing is left applied' {
    [void](Invoke-Cli $Cli @('check')); Assert ($script:Code -eq 0) "The check of the backups ended with $($script:Code)."
    Assert ((Get-OwnPlan) -eq $own) 'The own power plan of the user is not as before.'
    $applied = @(Get-Status | Where-Object { $_.Condition -in 'Applied', 'ChangedSince', 'Interrupted' }); Assert (-not $applied) "Still applied: $($applied.Id -join ', ')"
}
Complete-Test
