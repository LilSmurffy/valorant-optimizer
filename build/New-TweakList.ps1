<#
.SYNOPSIS
  Writes docs\TWEAKS.md from the catalog, so that the documentation says the same as the app. Run it after changing the catalog.
#>
$ErrorActionPreference = 'Stop'
$dot = " $([char]0xB7) "
$root = Split-Path $PSScriptRoot
$tweaks = (Get-Content (Join-Path $root 'src\RemedyOs.Optimization\catalog.json') -Raw -Encoding utf8 | ConvertFrom-Json).tweaks
$needs = @{ intelHybrid = 'an Intel processor with P-cores and E-cores'; multipleGpus = 'two graphics chips'; notInsider = 'a Windows that is not an Insider version'; enterpriseEdition = 'Windows Enterprise or Education'; gpuScheduling = 'a graphics driver that supports it' }
$text = @('# All tweaks', '', 'Made from the catalog in the app by `build\New-TweakList.ps1`. Do not edit it by hand.', '',
    'None of them makes a promise. **Measured** means with numbers from a real PC, **Documented** means that the maker', 'describes the effect, **Unmeasured** means that nobody has shown a gain.')
foreach ($group in $tweaks | Group-Object category) {
    $text += '', "## $($group.Name)"
    foreach ($t in $group.Group) {
        $text += '', "### $($t.name)", '', $t.description, '', "- **Expect:** $($t.expectedBenefit)", "- **Evidence:** $($t.evidence). $($t.evidenceNote)"
        $facts = @("**Risk:** $($t.risk)", "**Profiles:** $(if ($t.profiles) { $t.profiles -join ', ' } else { 'none, choose it yourself' })")
        if ($t.requiresAdministrator) { $facts += 'needs administrator rights' }
        if ($t.PSObject.Properties['restart']) { $facts += 'works after a restart' }
        $text += "- $($facts -join $dot)"
        if ($t.PSObject.Properties['requires']) {
            $text += "- **Only for:** $(($t.requires | ForEach-Object { if (-not $needs[$_]) { throw "Explain the requirement $_ in this script." }; $needs[$_] }) -join ', ')"
        }
        $i = 0; $links = foreach ($link in $t.references) { $i++; "[$(([uri]$link).Host -replace '^www\.')$(if ($t.references.Count -gt 1) { " ($i)" })]($link)" }
        $text += "- **Source:** $($links -join ', ')", "- **Id:** ``$($t.id)``"
    }
}
[IO.File]::WriteAllText((Join-Path $root 'docs\TWEAKS.md'), ($text -join "`n") + "`n")
