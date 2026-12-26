<#
.SYNOPSIS
  Checks the links between the documents: every file and every heading they point to must exist. Uses no network.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
function Get-Anchors([string]$File) {
    $code = $false
    foreach ($line in Get-Content $File -Encoding utf8) {
        if ($line -match '^\s*```') { $code = -not $code }
        elseif (-not $code -and $line -match '^#{1,6} (.+)$') { (($Matches[1].ToLowerInvariant() -replace '`|\*|\[|\]\([^)]*\)', '') -replace '[^\p{L}\p{N}\- _]', '').Trim() -replace ' ', '-' }
    }
}
$files = @(Get-ChildItem $root -Filter *.md) + @(Get-ChildItem (Join-Path $root 'docs'), (Join-Path $root 'legacy') -Filter *.md -Recurse)
$count = 0; $problems = @()
foreach ($file in $files) {
    $text = (Get-Content $file.FullName -Raw -Encoding utf8) -replace '(?ms)^\s*```.*?^\s*```', ''
    foreach ($match in [regex]::Matches($text, '\]\((?!https?:|mailto:)([^)\s]+)\)|(?:src|href)="(?!https?:)([^"]+)"')) {
        $count++
        $target, $anchor = ($match.Groups[1].Value + $match.Groups[2].Value).Split('#')
        $path = if ($target) { Join-Path $file.DirectoryName $target } else { $file.FullName }
        if (-not (Test-Path $path)) { $problems += "$($file.Name): $target does not exist" }
        elseif ($anchor -and @(Get-Anchors $path) -notcontains $anchor) { $problems += "$($file.Name): $target has no heading #$anchor" }
    }
}
if ($problems) { $problems; exit 1 }
"$count links in $($files.Count) documents are fine."; exit 0
