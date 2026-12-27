# This address used to download Valorant Optimizer and start it straight away.
# Running code from the internet unseen is not safe, so it now only says where to go. It downloads and runs nothing.
param([string]$Action, [string]$Only, [switch]$Yes, [string]$Source)   # accepted so that old command lines still work, but not used
Write-Host ''
Write-Host 'Valorant Optimizer is now RemedyOS.' -ForegroundColor Cyan
Write-Host 'Download it, with its SHA-256 checksums, from:'
Write-Host '  https://github.com/LilSmurffy/valorant-optimizer/releases/latest'
Write-Host ''
Write-Host 'Already using Valorant Optimizer? It keeps working, and RemedyOS can take over its backup.'
Write-Host 'Nothing was downloaded or changed.'
