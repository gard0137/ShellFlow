#requires -Version 5.1
# FlowShell workflow v1
function Invoke-Workflow {
Set-UiText -Window 'FlowShell Studio' -Id 'OrderFilter' -Text 'Pending'
Invoke-UiClick -Window 'FlowShell Studio' -Id 'ApplyFilter'
$rows = @(Read-UiTable -Window 'FlowShell Studio' -Id 'OrderGrid')
$rows | Format-Table -AutoSize
}

#region FlowShell runtime v1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase

function Find-UiControl {
    param([string]$Window, [string]$Id, [string]$Name)
    if (!$Window -or (!$Id -and !$Name)) { throw 'Specify a window title and a control ID or name.' }
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $title = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $Window)
    if ($Window -eq 'FlowShell Studio' -and $env:FLOWSHELL_STUDIO_PID) {
        $owner = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, [int]$env:FLOWSHELL_STUDIO_PID)
        $title = [System.Windows.Automation.AndCondition]::new($title, $owner)
    }
    if ($Id) {
        $match = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    } else {
        $match = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $windows = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $title)
        if ($windows.Count -gt 1) { throw "More than one window titled '$Window'. Close duplicate windows." }
        if ($windows.Count -eq 1) {
            $controls = $windows[0].FindAll([System.Windows.Automation.TreeScope]::Descendants, $match)
            if ($controls.Count -gt 1) { throw "Multiple matches for '$Id$Name' in '$Window'. Choose a unique ID." }
            if ($controls.Count -eq 1 -and $controls[0].Current.IsEnabled) { return $controls[0] }
        }
        Start-Sleep -Milliseconds 120
    } while ($timer.Elapsed.TotalSeconds -lt 4)
    throw "Could not find an enabled '$Id$Name' in '$Window'. Check that the window is open and the selector is current."
}

function Set-UiText {
    param([string]$Window, [string]$Id, [string]$Name, [string]$Text)
    $control = Find-UiControl $Window $Id $Name
    if ($control.Current.IsPassword) { throw 'Password fields are excluded.' }
    $value = $null
    if (!$control.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$value) -or $value.Current.IsReadOnly) {
        throw 'This control does not support editing through ValuePattern.'
    }
    $value.SetValue($Text)
}

function Invoke-UiClick {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    $action = $null
    if ($control.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$action)) {
        $action.Invoke()
    } elseif ($control.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$action)) {
        $action.Toggle()
    } elseif ($control.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$action)) {
        $action.Select()
    } else { throw 'This control does not expose an invoke, toggle or select action.' }
}

function Read-UiTable {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    $grid = $null
    if (!$control.TryGetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern, [ref]$grid)) {
        throw 'This table does not expose GridPattern.'
    }
    $rows = $grid.Current.RowCount
    $columns = $grid.Current.ColumnCount
    $table = $null
    $headers = @()
    if ($control.TryGetCurrentPattern([System.Windows.Automation.TablePattern]::Pattern, [ref]$table)) {
        $headers = @($table.Current.GetColumnHeaders())
    }
    $keys = @()
    for ($j = 0; $j -lt $columns; $j++) {
        $key = if ($headers[$j]) { $headers[$j].Current.Name }
        if (!$key -or $keys -contains $key) {
            $key = "Column$($j+1)"
            while ($keys -contains $key) { $key += '_' }
        }
        $keys += $key
    }
    for ($i = 0; $i -lt $rows; $i++) {
        $row = [ordered]@{}
        for ($j = 0; $j -lt $columns; $j++) {
            $cell = $grid.GetItem($i, $j)
            if (!$cell) { throw "Grid could not provide cell ($i, $j)." }
            if ($cell.Current.IsPassword) { throw 'Password fields are excluded.' }
            $value = $null
            if ($cell.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$value)) {
                $text = $value.Current.Value
            } else { $text = $cell.Current.Name }
            $row[$keys[$j]] = $text
        }
        [pscustomobject]$row
    }
}

Invoke-Workflow
#endregion
