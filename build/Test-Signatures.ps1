<#
.SYNOPSIS
  Checks who signed the programs and libraries of a build, and fails when a signature is missing that should be there.
.DESCRIPTION
  Libraries of other companies must still have the signature of their maker. RemedyOS' own files must either all be signed by the
  given publisher, with a time stamp, or all be unsigned. Unsigned is said plainly, because Windows warns about it or blocks it.
.PARAMETER Path
  Folders with programs, or single files such as the installer.
.PARAMETER Publisher
  The name in the certificate. Without it, RemedyOS' own files must be unsigned.
#>
param([Parameter(Mandatory)][string[]]$Path, [string]$Publisher)
$ErrorActionPreference = 'Stop'
$files = foreach ($p in $Path) { if (Test-Path $p -PathType Container) { Get-ChildItem $p -Recurse -File -Include *.exe, *.dll, *.msi } else { Get-Item $p } }
if (-not $files) { throw 'There is nothing to check.' }
$own = @($files | Where-Object Name -match '^remedyos'); $others = @($files | Where-Object Name -notmatch '^remedyos'); $wrong = @()
foreach ($file in $others) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($signature.Status -ne 'Valid') { $wrong += "$($file.Name): the signature of its maker is $($signature.Status)" }
}
foreach ($file in $own) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if (-not $Publisher) { if ($signature.Status -ne 'NotSigned') { $wrong += "$($file.Name): $($signature.Status), although no publisher was given" }; continue }
    $name = if ($signature.SignerCertificate) { $signature.SignerCertificate.GetNameInfo('SimpleName', $false) }
    if ($signature.Status -ne 'Valid') { $wrong += "$($file.Name): $($signature.Status)" }
    elseif ($name -ne $Publisher) { $wrong += "$($file.Name): signed by $name instead of $Publisher" }
    elseif (-not $signature.TimeStamperCertificate) { $wrong += "$($file.Name): no time stamp, so the signature ends together with the certificate" }
}
if ($wrong) { $wrong; throw "$($wrong.Count) of $($files.Count) files are not signed as they should be." }
"$($others.Count) files of other companies still have the signature of their maker."
if ($Publisher) { "All $($own.Count) files of RemedyOS are signed by $Publisher and have a time stamp." }
else { "The $($own.Count) files of RemedyOS are NOT signed. Windows warns about them, and Smart App Control does not let them start." }
