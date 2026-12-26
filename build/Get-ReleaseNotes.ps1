<#
.SYNOPSIS
  Writes the text of a release: the newest part of CHANGELOG.md, and how to check the download.
.DESCRIPTION
  Fails when the changelog has no part for this version, or still says "not released".
#>
param([switch]$Release)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$props = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup
$version = "$($props.VersionPrefix)" + $(if (-not $Release) { "-$($props.VersionSuffix.'#text')" })
$changes = Get-Content (Join-Path $root 'CHANGELOG.md') -Raw -Encoding utf8
if ($changes -notmatch "(?ms)^## $([regex]::Escape($version)) - ([^\r\n]+)\r?\n(.+?)(?=^## |\z)") { throw "CHANGELOG.md has no part for $version." }
$date, $text = $Matches[1], $Matches[2].Trim()
if ($date -notmatch '^\d{4}-\d{2}-\d{2}$') { throw "CHANGELOG.md says ""$date"" for $version. Put the date there first." }
# On a release page every line break counts, so wrapped lines are joined
$text = $text -replace '(?<=\S)\r?\n {0,2}(?!\s|- |#|\||```)', ' '
# The links in the changelog are relative to the project
$text = $text -replace '\]\((?!https?:)([^)]+)\)', "](https://github.com/LilSmurffy/valorant-optimizer/blob/v$version/`$1)"
@"
$text

## Download

| File | For |
| --- | --- |
| ``RemedyOs-$version-win-x64-setup.msi`` | Most PCs. Installs for all users, in Program Files |
| ``RemedyOs-$version-win-x64-portable.zip`` | Runs from any folder, without installing |
| ``...-arm64-...`` | Windows on ARM. Only tried on a virtual PC |

The programs are not signed yet, so Windows may warn about them. Compare the file with its line in ``SHA256SUMS.txt`` first:

``````powershell
Get-FileHash .\RemedyOs-$version-win-x64-setup.msi
``````

With the GitHub command line tool, you can also check that GitHub built the file from this source code:

``````powershell
gh attestation verify .\RemedyOs-$version-win-x64-setup.msi --repo LilSmurffy/valorant-optimizer
``````
"@
