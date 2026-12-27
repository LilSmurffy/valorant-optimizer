# What the tests of the list pages share: Services, Startup, Tasks and Apps. Dot-source this file after TestKit.ps1.
function Search-List([string]$Text) { Set-Text (Wait-For { Find-Id 'ListSearch' } 'ListSearch') $Text; Start-Sleep -Milliseconds 500 }
function Wait-List([int]$Seconds = 40) { [void](Wait-For { (($c = Find-Id 'ListCount') -and $c.Current.Name -match '\d') -and -not (Find-Name 'Reading' 'ProgressBar') } 'the list' $Seconds) }
function Open-Tab([string]$Id) { Select-Element (Find-Id "Tab$Id"); Start-Sleep -Milliseconds 400; Wait-List }
function Get-Rows { $list = Wait-For { Find-Id 'List' } 'the list'; @($list.FindAll($script:Tree::Children, [Windows.Automation.PropertyCondition]::new($script:Ae::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem))) }
function Get-Row([string]$Like) { Wait-For { Get-Rows | Where-Object { $_.Current.Name -like $Like } | Select-Object -First 1 } "a row like '$Like'" }
# The list is read again now and then, which replaces its rows, so look the row up again if it went away meanwhile
function Select-Row([string]$Like, [switch]$Off) {
    foreach ($try in 1..4) {
        try {
            $row = (Get-Row $Like).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern); if ($Off) { $row.RemoveFromSelection() } else { $row.AddToSelection() }
            Start-Sleep -Milliseconds 200; return
        } catch { if ($try -eq 4) { throw }; Start-Sleep -Milliseconds 700 }
    }
}
function Escape([string]$Text) { [Management.Automation.WildcardPattern]::Escape($Text) }
function Test-Button([string]$Id) { (Find-Id $Id).Current.IsEnabled }
