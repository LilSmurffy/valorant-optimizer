# What the tests with real changes share. Dot-source this file.
# These scripts change Windows and install programs. They only run on the PCs of GitHub, which are thrown away after every job.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or -not $env:RUNNER_TEMP) { throw 'This test changes Windows for real. It only runs on the throwaway PCs of GitHub.' }
$script:Failed = 0; $script:Project = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

function Assert($Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Step([string]$Name, [scriptblock]$Do) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $Do; '  pass  {0} ({1:N1} s)' -f $Name, $clock.Elapsed.TotalSeconds }
    catch { $script:Failed++; "  FAIL  $Name"; "        $($_.Exception.Message)" }
}
function Complete-Test { if ($script:Failed) { "`n$($script:Failed) steps failed."; exit 1 }; "`nAll steps passed."; exit 0 }

# Runs the command line tool of RemedyOS. Returns what it wrote as an object, and keeps the exit code in $script:Code
function Invoke-Cli([string]$Exe, [string[]]$Options) {
    # Windows PowerShell takes every line that a program writes as an error for an error of its own, and would stop here
    $ErrorActionPreference = 'Continue'
    $text = (& $Exe @Options '--json' 2>&1 | ForEach-Object { "$_" }) -join "`n"; $script:Code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'; $start = $text.IndexOfAny([char[]]'[{'); if ($start -lt 0) { throw "remedyos-cli $($Options -join ' ') ended with $($script:Code) and wrote: $text" }
    # Windows PowerShell hands a list on as one object, so it is taken apart here
    foreach ($item in (ConvertFrom-Json $text.Substring($start))) { $item }
}

# Reads a value without the help of RemedyOS: "kind: data", or "not set"
function Read-Value([string]$Path, [string]$Name) {
    $hive, $sub = $Path.Split('\', 2)
    $root = if ($hive -in 'HKLM', 'HKEY_LOCAL_MACHINE') { [Microsoft.Win32.Registry]::LocalMachine } else { [Microsoft.Win32.Registry]::CurrentUser }
    $key = $root.OpenSubKey($sub); if (-not $key) { return 'not set' }
    try {
        if ($Name -notin $key.GetValueNames()) { return 'not set' }
        "$($key.GetValueKind($Name)): $(@($key.GetValue($Name, $null, 'DoNotExpandEnvironmentNames')) -join '|')"
    } finally { $key.Dispose() }
}
# Everything a power plan says about one setting: plugged in, and on battery
function Read-Power([string]$Plan, [string]$Group, [string]$Setting) {
    $found = @(powercfg /query $Plan $Group $Setting 2>$null | Select-String '0x([0-9a-f]{8})\s*$' | ForEach-Object { [Convert]::ToUInt32($_.Matches[0].Groups[1].Value, 16) })
    if ($found.Count -ge 2) { [pscustomobject]@{ PluggedIn = $found[-2]; Battery = $found[-1] } }
}
function Get-ActivePlan { if ("$(powercfg /getactivescheme)" -match '[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}') { $Matches[0] } }
function Get-Plans { @(powercfg /list | Select-String '[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}' | ForEach-Object { $_.Matches[0].Value } | Sort-Object) }

function Invoke-Msi([string[]]$Options, [int]$Expected = 0) {
    $log = Join-Path $env:RUNNER_TEMP 'msi.log'
    for ($try = 0; $try -eq 0 -or ($process.ExitCode -eq 1618 -and $try -lt 12); $try++) {
        if ($try) { Start-Sleep 5 }   # another installer is busy
        $process = Start-Process msiexec.exe -ArgumentList ($Options + '/qn', '/norestart', '/l*v', "`"$log`"") -PassThru -Wait
    }
    if ($process.ExitCode -ne $Expected) { throw "Windows Installer ended with $($process.ExitCode) instead of $Expected. $((Get-Content $log | Select-String 'value 3|error \d{4}' | Select-Object -First 3) -join ' ')" }
}
function Get-InstalledEntry([string]$Name = 'RemedyOs') {
    @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -like $Name })
}
