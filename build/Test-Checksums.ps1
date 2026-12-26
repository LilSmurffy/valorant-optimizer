<#
.SYNOPSIS
  Compares the files in a folder with the SHA256SUMS lists next to them. Fails when one is missing or different.
#>
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'Stop'
$lines = @(Get-Content (Join-Path $Folder 'SHA256SUMS*.txt') | Where-Object { $_.Trim() })
if (-not $lines) { throw 'There are no checksums.' }
foreach ($line in $lines) {
    if ($line -notmatch '^([0-9a-f]{64})  ([^\\/:]+)$') { throw "This is not a checksum line: $line" }
    $should, $name = $Matches[1], $Matches[2]
    if ((Get-FileHash -LiteralPath (Join-Path $Folder $name) -Algorithm SHA256).Hash -ne $should) { throw "$name does not match its checksum." }
    "OK  $name"
}
