<#
.SYNOPSIS
  Writes the text of a release: the newest part of CHANGELOG.md, and how to check the download.
.DESCRIPTION
  Fails when the changelog has no part for this version, or still says "not released".
.PARAMETER Signed
  Say that the files have the signature of a publisher. Otherwise the text says plainly that they do not, and what that means.
#>
param([switch]$Release, [switch]$Signed)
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
$trust = if ($Signed) { 'The programs and the installer are signed. Windows can still ask about a new file that few people have downloaded.' } else { @'
**The programs are not signed by a publisher yet.** Windows can warn about them, and [the user guide](https://github.com/LilSmurffy/valorant-optimizer/blob/main/docs/GUIDE.md#when-windows-blocks-remedyos) says what each warning means.
On a PC with **Smart App Control on, this version does not start**, and Setup says so before it installs anything. Please do not switch any protection off for RemedyOS.
'@ }
$trust = $trust -replace '\r?\n', ' '
@"
$text

## Download

| File | For |
| --- | --- |
| ``RemedyOs-$version-win-x64-setup.msi`` | Most PCs. Installs for all users, in Program Files |
| ``RemedyOs-$version-win-x64-portable.zip`` | Runs from any folder, without installing |
| ``...-arm64-...`` | Windows on ARM. Only tried on a virtual PC |

$trust

Compare the file with its line in ``SHA256SUMS.txt`` before you open it:

``````powershell
Get-FileHash .\RemedyOs-$version-win-x64-setup.msi
``````

With the GitHub command line tool, you can also check that GitHub built the file from this source code. That is no publisher signature, and Windows does not look at it:

``````powershell
gh attestation verify .\RemedyOs-$version-win-x64-setup.msi --repo LilSmurffy/valorant-optimizer
``````
"@
