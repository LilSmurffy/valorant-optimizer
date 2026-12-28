<#
.SYNOPSIS
  Really changes a few harmless things in Windows through the app, checks each with Windows' own tools, and undoes it.
.DESCRIPTION
  Not part of the normal tests. Only for a PC whose owner agreed. Needs administrator rights. What it changes, one after the other:
  a test key in the registry, "suggestions and tips", the Retail Demo Service, the task EduPrintProv, one startup app, the DNS servers of one
  adapter that is not connected, and a graphics preference for a test program during a game session. With -RestorePoint it asks Windows for a
  restore point first, which stays. It stops at the first problem and then puts the last thing back with Windows' own tools.
  RemedyOs keeps its history and its record of originals. "Restore everything" is never pressed, because it would also undo older changes.
.PARAMETER ChangeThisPC
  Without it, the same presses run in the sandbox as a rehearsal, and Windows must stay the same at every step.
.PARAMETER Startup
  Name of a startup app of your own account that is switched on. Without it, this step is left out.
.PARAMETER Adapter
  Name of a network adapter that is not connected. Without it, this step is left out.
#>
param(
    [switch]$ChangeThisPC, [switch]$RestorePoint, [string]$Startup, [string]$Adapter,
    [string]$Exe = (Join-Path $PSScriptRoot '..\..\src\RemedyOs.UI\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\RemedyOs.exe'),
    [string]$Screenshots
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestKit.ps1')
. (Join-Path $PSScriptRoot 'ListKit.ps1')
if ($ChangeThisPC -and -not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Start this in an administrator terminal.' }
# Programs that belong to an app package, and what they start, can get a private copy of the user's registry. Changes there would look real and not be
Add-Type -Namespace Package -Name Kernel -MemberDefinition '[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetCurrentPackageFullName(ref int length, System.Text.StringBuilder name);'
$length = 0; if ($ChangeThisPC -and [Package.Kernel]::GetCurrentPackageFullName([ref]$length, $null) -ne 15700) { throw 'This terminal belongs to an app package. Start Windows PowerShell from the Start menu instead.' }
if ($Adapter -and (Get-NetAdapter -Name $Adapter).Status -eq 'Up') { throw "$Adapter is connected. Choose one that is not." }

$gameName = "RemedyOsTestGame$PID"; $game = Join-Path $script:Data "$gameName.exe"
Add-Type -OutputAssembly $game -OutputType ConsoleApplication -TypeDefinition 'class Game { static void Main() { System.Threading.Thread.Sleep(5000); } }'
# The real app keeps its preferences here. The owner's file, if there is one, comes back at the end
$folder = if ($ChangeThisPC) { Join-Path $env:LOCALAPPDATA 'LilSmurffy\RemedyOs' } else { $script:Data }
$settings = Join-Path $folder 'settings.json'; $kept = if (Test-Path $settings) { [IO.File]::ReadAllBytes($settings) }
New-Item -ItemType Directory -Force $folder | Out-Null
@{ AdvancedMode = $true; Games = @(@{ Id = 'added-0123456789'; Name = $gameName; Executable = $game }) } | ConvertTo-Json -Depth 4 | Set-Content $settings

# ---------- What Windows itself says ----------
$suggestions = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
$suggestionNames = ((Get-Content -Raw (Join-Path $PSScriptRoot '..\..\src\RemedyOs.Optimization\catalog.json') | ConvertFrom-Json).tweaks | Where-Object id -eq 'no-windows-suggestions').registry.name
$approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
$graphics = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
$task = @{ TaskPath = '\Microsoft\Windows\Printing\'; TaskName = 'EduPrintProv' }
function Read-Value([string]$Key, [string]$Name) { $k = Get-Item $Key -ErrorAction SilentlyContinue; if ($k -and $k.GetValueNames() -contains $Name) { "$($k.GetValue($Name))" } else { 'not there' } }
# Asks a Windows service, which always sees the real registry, whatever this program sees
function Read-Outside([string]$Key, [string]$Name) { $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    (Invoke-CimMethod -Namespace root/default -ClassName StdRegProv -MethodName GetStringValue -Arguments @{ hDefKey = [uint32]2147483651; sSubKeyName = "$sid\$Key"; sValueName = $Name }).sValue }
function Read-Dns { $id = (Get-NetAdapter -Name $Adapter).InterfaceGuid
    foreach ($p in 'Tcpip', 'Tcpip6') { $v = Read-Value "HKLM:\SYSTEM\CurrentControlSet\Services\$p\Parameters\Interfaces\$id" 'NameServer'; if ($v -in '', 'not there') { 'automatic' } else { $v } } }

# Makes one change through the app, asks Windows, undoes it through the app, and asks Windows again
function Test-Change([string]$Name, [scriptblock]$Read, [string]$Expected, [scriptblock]$Make, [scriptblock]$Undo, [scriptblock]$Repair) {
    if ($script:Failed) { "  skip  $Name"; return }
    $script:Was = (& $Read) -join '; '; $script:Seen = ''; $script:Why = ''
    # The rehearsal runs on any PC, also on one where this is set already. A real run has to change something
    if (-not $ChangeThisPC -and $script:Was -like $Expected) { "  skip  $Name. It already is '$($script:Was)' on this PC."; return }
    Step $Name {
        try {
            Assert ($script:Was -notlike $Expected) "There is nothing to change: it already is '$($script:Was)'."
            & $Make; $script:Seen = (& $Read) -join '; '
            if ($ChangeThisPC) { Assert ($script:Seen -like $Expected) "Windows says '$($script:Seen)' and not '$Expected'." } else { Assert ($script:Seen -eq $script:Was) "The sandbox changed Windows: '$($script:Seen)'." }
            & $Undo
        }
        catch { $script:Why = " First problem: $($_.Exception.Message)"; throw }
        finally {
            $after = (& $Read) -join '; '
            if ($after -ne $script:Was) { & $Repair; throw "RemedyOs did not put it back: it was '$after'. Put back with Windows' own tools: $(((& $Read) -join '; ') -eq $script:Was).$($script:Why)" }
        }
    }
    "        Windows said: $($script:Was)  ->  $($script:Seen)  ->  $((& $Read) -join '; ')"
}
function Restore-Row([string]$Row) { Select-Row $Row; Open-Dialog (Wait-For { if (Test-Button 'ListRestore') { Find-Id 'ListRestore' } } 'Restore original'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change' }
function Approve { if (Find-Id 'AcceptRisk') { Approve-Risk } else { Click-Dialog 'PrimaryButton' } }

$script:Shots = $Screenshots; if ($Screenshots) { New-Item -ItemType Directory -Force $Screenshots | Out-Null }
$before = (Get-State | Select-Object -Skip 2) -join "`n"   # without RemedyOs's own two records
Start-App (Resolve-Path $Exe).Path $(if ($ChangeThisPC) { @() } else { @('--sandbox') })
try {
    Step 'Says which mode it runs in' { Open-Page 'PcDetails'; [void](Wait-For { (Get-Texts) -match '^\d+ %$' } 'live readings' 20); Assert ([bool]((Get-Texts) -eq 'Sandbox') -ne [bool]$ChangeThisPC) 'The wrong mode.' }
    if ($RestorePoint) {
        Step 'Restore point' {
            function Read-Newest { (Get-CimInstance -Namespace root/default -ClassName SystemRestore | Sort-Object SequenceNumber | Select-Object -Last 1).SequenceNumber }
            $number = Read-Newest; Open-Page 'Recovery'; Wait-Text 'Windows restore points'; Invoke-Element (Get-Id 'MakeRestorePoint')
            $answer = Wait-For { Get-Texts | Where-Object { $_ -match '^(Windows made|Not available in the sandbox|Windows refused|System protection is off)' } | Select-Object -First 1 } 'an answer' 150
            $made = (Read-Newest) -gt $number; $script:Answer = "$answer Newest number: $number -> $(Read-Newest)."
            Assert ($made -eq ($answer -like 'Windows made a restore point*')) "RemedyOs says '$answer', which is not true."; Shot 'Real-RestorePoint'
        }
        "        $($script:Answer)"
    }
    Test-Change 'Registry: a new key and value' { Read-Value 'HKCU:\Software\RemedyOsTest' 'Test'; "key: $(Test-Path HKCU:\Software\RemedyOsTest)"; "service: $(Read-Outside 'Software\RemedyOsTest' 'Test')" } 'Hello; key: True; service: Hello' {
        function Go([string]$Path) { Set-Text (Wait-For { Find-Id 'RegPath' } 'RegPath') $Path; Invoke-Element (Get-Id 'RegGo'); [void](Wait-For { (Get-Value (Get-Id 'RegPath')) -eq $Path -and (Get-TextOf 'RegNote') -match 'key|value' } "the key $Path") }
        Open-Page 'Registry'; [void](Wait-For { Find-Id 'RegPath' } 'the page'); Go 'HKCU\Software'
        Open-Dialog (Get-Id 'RegNewKey'); Set-Text (Wait-For { Find-Id 'RegKeyName' } 'RegKeyName') 'RemedyOsTest'; Click-Dialog 'PrimaryButton'; [void](Wait-For { Find-Name 'Make this key?' } 'the review'); Click-Dialog 'PrimaryButton'; Wait-Text 'Made 1 change'
        Go 'HKCU\Software\RemedyOsTest'; Open-Dialog (Get-Id 'RegNewValue'); Set-Text (Wait-For { Find-Id 'RegValueName' } 'RegValueName') 'Test'; Set-Text (Wait-For { Find-Id 'RegValueText' } 'RegValueText') 'Hello'; Click-Dialog 'PrimaryButton'
        [void](Wait-For { Find-Name 'Make this value?' } 'the review'); Click-Dialog 'PrimaryButton'; [void](Wait-For { (Get-Texts) -contains 'Hello' } 'the value')
    } {
        Open-Page 'Recovery'
        foreach ($name in 'Restore *RemedyOsTest\*Test', 'Restore *RemedyOsTest') { Open-Dialog (Wait-For { Find-Name $name 'Button' } $name); Shot 'Real-Recovery'; Click-Dialog 'PrimaryButton'; [void](Wait-For { -not (Find-Name $name 'Button') } 'the entry to go away') }
    } { Remove-Item HKCU:\Software\RemedyOsTest -Recurse -ErrorAction SilentlyContinue }

    $values = @($suggestionNames | ForEach-Object { Read-Value $suggestions $_ })
    Test-Change 'Privacy: suggestions and tips off' { $suggestionNames | ForEach-Object { Read-Value $suggestions $_ } } (($suggestionNames | ForEach-Object { '0' }) -join '; ') {
        Open-Page 'Privacy'; Switch-Element (Wait-For { Find-Name 'Select Turn off suggestions and tips' 'CheckBox' } 'the tweak'); Open-Dialog (Wait-For { if (Test-Button 'Review') { Find-Id 'Review' } } 'the review button'); Shot 'Real-Privacy'; Approve; Wait-Text 'Applied 1 change'
    } {
        # What was changed moves to another place in the long list
        Set-Text (Wait-For { Find-Name 'Search these tweaks' 'Edit' } 'the search') 'suggestions and tips'; Expand-Element (Wait-For { Find-Name 'Turn off suggestions and tips*' 'Button' } 'the tweak'); Open-Dialog (Wait-For { Find-Name 'Restore Turn off suggestions and tips' 'Button' } 'the restore button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 1 change'
    } { for ($i = 0; $i -lt $values.Count; $i++) { if ($values[$i] -eq 'not there') { Remove-ItemProperty $suggestions $suggestionNames[$i] -ErrorAction SilentlyContinue } else { Set-ItemProperty $suggestions $suggestionNames[$i] ([int]$values[$i]) } } }

    if (-not (Get-Service RetailDemo -ErrorAction SilentlyContinue)) { '  skip  This Windows has no Retail Demo Service.' } else {
    Test-Change 'Service: Retail Demo Service disabled' { (sc.exe qc RetailDemo | Select-String 'START_TYPE').Line.Split(':')[1].Trim() -replace '\s+', ' ' } '4 DISABLED' {
        Open-List 'Services' 'Services'; Search-List 'RetailDemo'; Select-Row '*'; Assert ((Get-TextOf 'ListMore') -like '*Service name: RetailDemo*') 'The wrong service.'
        Open-Dialog (Get-Id 'ListOff'); Approve; Wait-Text 'Made 1 change'; Wait-Text 'Changed by RemedyOs'; Shot 'Real-Service'
    } { Restore-Row '*' } { sc.exe config RetailDemo start= demand | Out-Null }
    }

    if (-not (Get-ScheduledTask @task -ErrorAction SilentlyContinue)) { '  skip  This Windows has no task EduPrintProv, or Task Scheduler is off.' } else {
    Test-Change 'Task: EduPrintProv off' { "$((Get-ScheduledTask @task).State)" } 'Disabled' {
        Open-Page 'Tasks'; Wait-List; Search-List 'EduPrintProv'; Select-Row 'EduPrintProv, *'; Open-Dialog (Get-Id 'ListOff'); Approve; Wait-Text 'Made 1 change'; [void](Get-Row 'EduPrintProv, *Disabled*')
    } { Restore-Row 'EduPrintProv, *' } { Enable-ScheduledTask @task | Out-Null }
    }

    if ($Startup) {
        $bytes = (Get-Item $approved).GetValue($Startup)
        Test-Change "Startup app: $Startup off" { ((Get-Item $approved).GetValue($Startup) | ForEach-Object { '{0:x2}' -f $_ }) -join ' ' } '03 *' {
            Open-List 'Startup' 'Startup'; Search-List $Startup; Select-Row "$Startup, *"; Open-Dialog (Get-Id 'ListOff'); Approve; Wait-Text 'Made 1 change'; [void](Get-Row "$Startup, *Disabled*"); Shot 'Real-Startup'
        } { Restore-Row "$Startup, *" } { Set-ItemProperty $approved $Startup ([byte[]]$bytes) }
    }
    if ($Adapter) {
        Test-Change "DNS of $Adapter" { Read-Dns } '9.9.9.9,149.112.112.112; 2620:fe::fe,2620:fe::9' {
            Open-Page 'Network'; Open-Dialog (Wait-For { Find-Name "Change the DNS servers of $Adapter" 'Button' } 'the DNS button'); Select-Element (Wait-For { Find-Name 'Quad9*' 'RadioButton' } 'Quad9'); Click-Dialog 'PrimaryButton'
            [void](Wait-For { Find-Name "Change the DNS servers of $Adapter`?" } 'the review'); Shot 'Real-Dns'; Click-Dialog 'PrimaryButton'; Wait-Text 'Made 2 changes'
        } { Open-Dialog (Wait-For { Find-Name "Restore the DNS servers of $Adapter" 'Button' } 'the restore button'); Click-Dialog 'PrimaryButton'; Wait-Text 'Restored 2 changes' } { Set-DnsClientServerAddress -InterfaceAlias $Adapter -ResetServerAddresses }
    }
    Step 'Games: a gaming profile can be put together' {
        Open-Page 'Games'; Open-Dialog { Find-Name "Set up gaming profile for $gameName" 'Button' }
        $script:HasChoice = [bool](Get-All 'CheckBox' (Get-Id 'Dialog') | Where-Object { $_.Cached.Name -like '*fast graphics card*' }); Click-Dialog 'CloseButton'
        if (-not $script:HasChoice) { '        This PC has no choice of graphics cards, so there is nothing that a session with only this setting could switch on.' }
    }
    if ($script:HasChoice) { Test-Change 'Games: a session, then the settings go back by themselves' { Read-Value $graphics $game } 'GpuPreference=2;' {
        Open-Page 'Games'; Open-Dialog { Find-Name "Set up gaming profile for $gameName" 'Button' }
        foreach ($b in @(Get-All 'CheckBox' (Get-Id 'Dialog'))) { $on = $b.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On'; if ($on -ne ($b.Cached.Name -like '*fast graphics card*')) { Switch-Element $b } }
        Click-Dialog 'PrimaryButton'; Open-Dialog { Find-Name "* profile: $gameName" 'Button' }
        # Only the preference of our own program may change here. Anything else belongs to the owner of this PC
        $lines = @(Get-All 'Text' (Get-Id 'Dialog') | ForEach-Object { $_.Cached.Name -split "`r?`n" } | Where-Object { $_ -match [char]0x2192 }); $script:Lines = $lines -join '; '
        if ($lines.Count -ne 1 -or $lines[0] -notlike 'Graphics preference*') { Click-Dialog 'CloseButton'; throw "Only the graphics preference may change, but the session shows: $($script:Lines)" }
        Shot 'Real-Session'; Approve; Wait-Text 'The settings are on. Start the game now.*'
    } { Start-Process $game -WindowStyle Hidden; Wait-Text 'The game is running.*'; Wait-Text 'The session ended' 25; Wait-Text 'Your own settings are back.' } { Remove-ItemProperty $graphics $game -ErrorAction SilentlyContinue } }
}
finally {
    Step 'Closes by itself and leaves no process behind' { Stop-App }
    if ($kept) { [IO.File]::WriteAllBytes($settings, $kept) } else { Remove-Item $settings -ErrorAction SilentlyContinue }
    $script:Stopped = $true
    Step -Always 'Power plans, game settings and privacy values are as they were' {
        $now = (Get-State | Select-Object -Skip 2) -join "`n"
        Assert ($now -eq $before) "Different: $((Compare-Object ($before -split "`n") ($now -split "`n") | ForEach-Object { "$($_.SideIndicator) $("$($_.InputObject)".Trim())" }) -join '; ')"
    }
    Remove-Item $script:Data -Recurse -Force -ErrorAction SilentlyContinue
    if ($script:Failed) { "`n$($script:Failed) step(s) failed."; exit 1 }
    "`nAll steps passed."
}
