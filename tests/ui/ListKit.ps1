# What the tests of the list pages share: Services, Startup, Tasks and Apps. Dot-source this file after TestKit.ps1.
function Search-List([string]$Text) { Set-Text (Wait-For { Find-Id 'ListSearch' } 'ListSearch') $Text; Start-Sleep -Milliseconds 500 }
# A list can be empty, which has to last a moment, because it is also empty before Windows answers
function Wait-List([int]$Seconds = 40) {
    [void](Wait-For { if (Find-Name 'Reading' 'ProgressBar') { return }; if (($c = Find-Id 'ListCount') -and $c.Current.Name -match '\d') { return $true }
        if (Find-Name 'Nothing to show.' 'Text') { Start-Sleep 2; [bool]((Find-Name 'Nothing to show.' 'Text') -and -not (Find-Name 'Reading' 'ProgressBar')) } } 'the list' $Seconds)
}
# A page can open with a short list of suggestions, which may be empty. The tests want the tab with everything
function Open-List([string]$Page, [string]$Tab) { Open-Page $Page; Open-Tab $Tab }
function Open-Tab([string]$Id) { Select-Element (Get-Id "Tab$Id"); Start-Sleep -Milliseconds 400; Wait-List }
function Get-Rows { $list = Wait-For { Find-Id 'List' } 'the list'; $row = [Windows.Automation.PropertyCondition]::new($script:Ae::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    # A heading in the list is a row that cannot be selected
    @($list.FindAll($script:Tree::Children, [Windows.Automation.AndCondition]::new($row, [Windows.Automation.PropertyCondition]::new($script:Ae::IsEnabledProperty, $true)))) }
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
# The buttons below a list are only there when they fit to what is selected
function Test-Button([string]$Id) { $b = Find-Id $Id; [bool]($b -and $b.Current.IsEnabled) }
