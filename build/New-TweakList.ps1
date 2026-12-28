<#
.SYNOPSIS
  Writes docs\TWEAKS.md from the catalog, so that the documentation says the same as the app. Run it after changing the catalog.
#>
$ErrorActionPreference = 'Stop'
$dot = " $([char]0xB7) "
$root = Split-Path $PSScriptRoot
$tweaks = (Get-Content (Join-Path $root 'src\RemedyOs.Optimization\catalog.json') -Raw -Encoding utf8 | ConvertFrom-Json).tweaks
$needs = @{ choicesNotProtected = 'a Windows without its driver that guards such choices (UCPD). With it, use Settings > Personalization > Taskbar'; intelHybrid = 'an Intel processor with P-cores and E-cores'; multipleGpus = 'two graphics chips'; notInsider = 'a Windows that is not an Insider version'; enterpriseEdition = 'Windows Enterprise or Education'; gpuScheduling = 'a graphics driver that supports it'; battery = 'a PC with a battery'; edge122 = 'Microsoft Edge 122 or newer'; vscode199 = 'Visual Studio Code 1.99 or newer' }
$classes = @{ Documented = 'A, documented'; Measured = 'B, measured'; Unmeasured = 'C, depends on the PC' }
$tests = @{ RealPc = 'on a real PC, in the sandbox and simulated'; VirtualPc = 'on a virtual PC with a real Windows, in the sandbox and simulated'; Sandbox = 'in the sandbox and simulated'; Simulated = 'simulated' }
$names = @{ BatterySaver = 'Battery Saver' }
$text = @('# All tweaks', '', 'Made from the catalog in the app by `build\New-TweakList.ps1`. Do not edit it by hand.', '',
    "There are $($tweaks.Count). None of them makes a promise. Class **A** means that the maker documents what the setting does, which is no",
    'proof of more speed. Class **B** means that a benefit was measured and can be repeated. Class **C** means that it depends', 'on the PC, or that nobody has shown one. What was looked at and left out is in [TWEAK-CATALOG.md](TWEAK-CATALOG.md).')
foreach ($name in $tweaks.category | Select-Object -Unique) {
    $text += '', "## $name"
    foreach ($t in $tweaks | Where-Object category -EQ $name) {
        $text += '', "### $($t.name)", '', $t.description, '', "- **How:** $($t.technical)", "- **Expect:** $($t.expectedBenefit)", "- **Downside:** $($t.disadvantages)", "- **Evidence:** $($classes[$t.evidence]). $($t.evidenceNote)"
        if ($t.PSObject.Properties['irreversible']) { $text += "- **Cannot be undone:** $($t.irreversible)" }
        $facts = @("**Risk:** $($t.risk)", "**Profiles:** $(if ($t.profiles) { ($t.profiles | ForEach-Object { if ($names[$_]) { $names[$_] } else { $_ } }) -join ', ' } else { 'none, choose it yourself' })")
        if ($t.requiresAdministrator) { $facts += 'needs administrator rights' }
        if ($t.PSObject.Properties['restart']) { $facts += if ($t.restart -eq 'SignOut') { 'works after signing out' } else { 'works after a restart' } }
        $facts += "tested $($tests[$(if ($t.PSObject.Properties['tested']) { $t.tested } else { 'Sandbox' })])"
        if ($t.PSObject.Properties['windows']) { $facts += "from Windows build $($t.windows.minBuild)" }
        $text += "- $($facts -join $dot)"
        if ($t.PSObject.Properties['requires']) {
            $text += "- **Only for:** $(($t.requires | ForEach-Object { if (-not $needs[$_]) { throw "Explain the requirement $_ in this script." }; $needs[$_] }) -join ', ')"
        }
        if ($t.PSObject.Properties['policies']) { $rules = @($t.policies | ForEach-Object { '`' + $_.path + '\' + $_.name + '`' }) -join ', '; $text += "- **Not offered when** a policy decides it already: $rules" }
        $i = 0; $links = foreach ($link in $t.references) { $i++; "[$(([uri]$link).Host -replace '^www\.')$(if ($t.references.Count -gt 1) { " ($i)" })]($link)" }
        $text += "- **Source:** $($links -join ', ')", "- **Id:** ``$($t.id)``"
    }
}
[IO.File]::WriteAllText((Join-Path $root 'docs\TWEAKS.md'), ($text -join "`n") + "`n")
