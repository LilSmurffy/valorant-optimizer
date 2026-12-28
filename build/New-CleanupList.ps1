<#
.SYNOPSIS
  Writes docs\CLEANUP.md from the rules of the cleanup, so that the documentation says the same as the app. Run it after changing cleanup.json.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$catalog = Get-Content (Join-Path $root 'src\RemedyOs.Optimization\Cleanup\cleanup.json') -Raw -Encoding utf8 | ConvertFrom-Json
$tweaks = @{}; foreach ($t in (Get-Content (Join-Path $root 'src\RemedyOs.Optimization\catalog.json') -Raw -Encoding utf8 | ConvertFrom-Json).tweaks) { $tweaks[$t.id] = $t }
$kinds = [ordered]@{ App = 'Apps'; Startup = 'Startup'; Service = 'Services'; Task = 'Scheduled tasks'; Feature = 'Windows features'; Setting = 'Settings' }
$presets = [ordered]@{ Essentials = 'Safe Essentials'; Balanced = 'Balanced'; Gaming = 'Competitive Gaming'; Laptop = 'Laptop'; Privacy = 'Privacy'; Minimal = 'Minimal / Advanced' }
$keeps = @{ GamePass = 'Game Pass and Xbox'; Recording = 'Recording and streaming'; OneDrive = 'OneDrive and file sync'; Teams = 'Microsoft Teams'; Printing = 'Printing and scanning'; StoreApps = 'Apps from the Microsoft Store'; Development = 'Development, WSL and Hyper-V'; Bluetooth = 'Bluetooth'; RemoteAccess = 'Remote access'; Accessibility = 'Accessibility'; MakerControls = "Controls of the PC's maker"; Camera = 'Camera and microphone'; Vpn = 'VPN'; WiFi = 'Wi-Fi' }
$ways = @{ App = 'Install it again'; Startup = 'Switch it on again'; Service = 'Restore the start type'; Task = 'Switch it on again'; Feature = 'Switch it on again, then restart'; Setting = 'Restore the value' }
function Get-Of($Rule, [string]$Name) { if ($Rule.PSObject.Properties[$Name]) { $Rule.$Name } }
# A tweak is described once, in catalog.json
$rules = foreach ($r in $catalog.rules) {
    $t = if ($r.kind -eq 'Setting') { $tweaks[$r.tweak] }
    [pscustomobject]@{ Id = $r.id; Kind = $r.kind; Group = $r.group; Title = $(if ($t) { $t.name } else { $r.title }); Stops = $(if ($t) { $t.disadvantages } else { $r.stops }); Risk = $(if ($t) { $t.risk } else { $r.risk })
        Loses = $(if ($t) { Get-Of $t 'irreversible' } else { Get-Of $r 'loses' }); Source = $(if ($t) { $t.references[0] } else { $r.source }); Propose = @(Get-Of $r 'propose'); Offer = @(Get-Of $r 'offer'); Keep = @(Get-Of $r 'keep' | Where-Object { $_ })
        Only11 = $r.on -eq 'win11'; Gone = [bool](Get-Of $r 'gone'); Target = $(if ($t) { "tweak ``$($t.id)``" } elseif ($r.kind -eq 'Startup' -and (Get-Of $r 'family')) { "``$($r.family)``" } else { (@($r.targets) | ForEach-Object { "``$_``" }) -join ', ' }) }
}
function Get-Count([string]$Kind, [string]$Preset, [string]$How) { @($rules | Where-Object { $_.Kind -eq $Kind -and $_.$How -contains $Preset }).Count }
$text = @('# What the cleanup can change', '', 'Made from the rules in the app by `build\New-CleanupList.ps1`. Do not edit it by hand.', '',
    "There are $($rules.Count) rules, version $($catalog.version), last reviewed on $($catalog.reviewed). Each one names exactly one thing. RemedyOS does not guess: what no rule names is never",
    'suggested. A rule only fits Windows 10 22H2 and Windows 11 22H2 to 26H2, and those marked *Windows 11* only the latter. On every other Windows, RemedyOS shows the', 'list and selects nothing.', '',
    'The number of rules says nothing about your PC. Most of these things are on no single PC together, and the app counts what it finds on yours.', '', '## How many, by kind and preset', '',
    'The first number is what a preset proposes, the second what it only shows for you to decide. **Apps are never ticked by a preset,** because the data of an app is', 'lost with it: a proposed app is a suggestion that you tick yourself.', '',
    "| | Rules | $(($presets.Values) -join ' | ') |", "| --- | --- |$(' --- |' * $presets.Count)")
foreach ($k in $kinds.Keys) { $text += "| $($kinds[$k]) | $(@($rules | Where-Object Kind -EQ $k).Count) | $((@($presets.Keys) | ForEach-Object { "$(Get-Count $k $_ 'Propose') + $(Get-Count $k $_ 'Offer')" }) -join ' | ') |" }
$text += "| **All** | **$($rules.Count)** | $((@($presets.Keys) | ForEach-Object { $p = $_; "$(@($rules | Where-Object { $_.Propose -contains $p }).Count) + $(@($rules | Where-Object { $_.Offer -contains $p }).Count)" }) -join ' | ') |"
$risks = (@('Low', 'Moderate', 'High') | ForEach-Object { $x = $_; "$(@($rules | Where-Object Risk -EQ $x).Count) $($x.ToLowerInvariant())" }) -join ', '
$text += '', "**Custom** starts empty. By risk: $risks."
foreach ($k in $kinds.Keys) {
    $text += '', "## $($kinds[$k])"
    if ($k -eq 'App') { $text += '', 'Only for your account. Other accounts, and what Windows keeps for new ones, stay as they are. An app marked *gone* is no longer in the Microsoft Store, so it may not come back.' }
    if ($k -eq 'Setting') { $text += '', 'Each of these is a tweak too, with the exact values and the evidence in [TWEAKS.md](TWEAKS.md). It is the same saved original, whichever page you use.' }
    foreach ($g in $rules | Where-Object Kind -EQ $k | Select-Object -ExpandProperty Group -Unique) {
        $text += '', "### $g", '', '| What | What stops working | Stays when you use | Proposed by | Exactly |', '| --- | --- | --- | --- | --- |'
        foreach ($r in $rules | Where-Object { $_.Kind -eq $k -and $_.Group -eq $g }) {
            $marks = @(if ($r.Risk -ne 'Low') { "$($r.Risk) risk" }; if ($r.Only11) { 'Windows 11' }; if ($r.Gone) { 'gone' })
            $names = @($r.Propose | Where-Object { $_ } | ForEach-Object { if (-not $presets[$_]) { throw "$($r.Id): the preset $_ has no name in this script." }; $presets[$_] })
            $kept = @($r.Keep | ForEach-Object { if (-not $keeps[$_]) { throw "$($r.Id): $_ has no name in this script." }; $keeps[$_] })
            $text += "| [$($r.Title)]($($r.Source))$(if ($marks) { " *($($marks -join ', '))*" }) | $($r.Stops -replace '\|', '\|')$(if ($r.Loses) { " **Lost:** $($r.Loses -replace '\|', '\|')" }) | $($kept -join ', ') | $(if ($names) { $names -join ', ' } else { 'none, choose it yourself' }) | $($r.Target -replace '\|', '\|') |"
        }
    }
    $text += '', "Way back: $($ways[$k])."
}
[IO.File]::WriteAllText((Join-Path $root 'docs\CLEANUP.md'), ($text -join "`n") + "`n")
