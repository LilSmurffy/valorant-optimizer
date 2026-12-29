<#
.SYNOPSIS
  Turns a copy of the installer into another product of the same family, for the tests of updates. Installs nothing.
.PARAMETER Msi
  The copy. It is changed.
.PARAMETER Broken
  Installs one file that the programs need under a wrong name, so that they do not start.
.PARAMETER Code
  The code of the new product.
#>
param([Parameter(Mandatory)][string]$Msi, [switch]$Broken, [guid]$Code = [guid]::NewGuid())
$ErrorActionPreference = 'Stop'
$installer = New-Object -ComObject WindowsInstaller.Installer
function Invoke-Member($Object, [string]$Name, [string]$How, $Arguments) { $Object.GetType().InvokeMember($Name, $How, $null, $Object, $Arguments) }
$database = Invoke-Member $installer 'OpenDatabase' 'InvokeMethod' @((Resolve-Path $Msi).Path, 1)
try {
    function Invoke-Query([string]$Query) {
        $view = Invoke-Member $database 'OpenView' 'InvokeMethod' @($Query); [void](Invoke-Member $view 'Execute' 'InvokeMethod' $null)
        if ($Query -like 'SELECT*') { while ($row = Invoke-Member $view 'Fetch' 'InvokeMethod' $null) { , @(1, 2 | ForEach-Object { Invoke-Member $row 'StringData' 'GetProperty' @([int]$_) }) } }
        [void](Invoke-Member $view 'Close' 'InvokeMethod' $null); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
    }
    Invoke-Query "UPDATE ``Property`` SET ``Value`` = '$($Code.ToString('B').ToUpper())' WHERE ``Property`` = 'ProductCode'"
    if ($Broken) {
        $file = @(Invoke-Query 'SELECT `File`, `FileName` FROM `File`' | Where-Object { $_[1] -match '(^|\|)remedyos-cli\.dll$' }); if ($file.Count -ne 1) { throw 'The file to leave out was not found.' }
        Invoke-Query "UPDATE ``File`` SET ``FileName`` = 'missing.dll' WHERE ``File`` = '$($file[0][0])'"
    }
    # Every installer has a code of its own. With the old one, Windows would take the file it already knows
    $summary = Invoke-Member $database 'SummaryInformation' 'GetProperty' @(1)
    [void](Invoke-Member $summary 'Property' 'SetProperty' @(9, [guid]::NewGuid().ToString('B').ToUpper())); [void](Invoke-Member $summary 'Persist' 'InvokeMethod' $null)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($summary)
    [void](Invoke-Member $database 'Commit' 'InvokeMethod' $null)
}
finally { foreach ($o in $database, $installer) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($o) }; [GC]::Collect() }
