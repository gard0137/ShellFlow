#region ShellFlow UI Automation v2
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase

function Find-UiControl {
    param([string]$Window, [string]$Id, [string]$Name, [double]$Timeout = 4, [switch]$Optional)
    if (!$Window -or (!$Id -and !$Name)) { throw 'Specify a window title and a control ID or name.' }
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $title = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $Window)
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
            if ($controls.Count -eq 1 -and ($Optional -or $controls[0].Current.IsEnabled)) { return $controls[0] }
        }
        if ($Optional) { return }
        Start-Sleep -Milliseconds 120
    } while ($timer.Elapsed.TotalSeconds -lt $Timeout)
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


function Get-UiText {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    if ($control.Current.IsPassword) { throw 'Password fields are excluded.' }
    $pattern = $null
    if ($control.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pattern)) {
        return $pattern.Current.Value
    }
    if ($control.TryGetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern, [ref]$pattern)) {
        return $pattern.DocumentRange.GetText(-1)
    }
    return $control.Current.Name
}

function Get-UiPattern {
    param($Control, $Pattern, $Description)
    $instance = $null
    if (!$Control.TryGetCurrentPattern($Pattern, [ref]$instance)) {
        throw "The selected element does not support $Description."
    }
    return $instance
}

function Get-UiItems {
    param([string]$Window, [string]$Id, [string]$Name, [switch]$Elements)
    $control = Find-UiControl $Window $Id $Name
    $expand = $null
    if ($control.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$expand) -and
        $expand.Current.ExpandCollapseState -eq 'Collapsed') {
        $expand.Expand()
        Start-Sleep -Milliseconds 180
    }
    $selectable = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::IsSelectionItemPatternAvailableProperty, $true)
    $children = $control.FindAll([System.Windows.Automation.TreeScope]::Descendants, $selectable)
    foreach ($item in $children) {
        if ($Elements) { $item } else { $item.Current.Name }
    }
}

function Select-UiItem {
    param([string]$Window, [string]$Id, [string]$Name, [string]$Item)
    $options = @(Get-UiItems $Window $Id $Name -Elements | Where-Object { $_.Current.Name -eq $Item })
    if ($options.Count -ne 1) { throw "Expected one list item named '$Item', found $($options.Count)." }
    $pattern = Get-UiPattern $options[0] ([System.Windows.Automation.SelectionItemPattern]::Pattern) 'selection'
    $pattern.Select()
}

function Get-UiSelection {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    $pattern = Get-UiPattern $control ([System.Windows.Automation.SelectionPattern]::Pattern) 'selection'
    foreach ($item in $pattern.Current.GetSelection()) { $item.Current.Name }
}

function Get-UiChecked {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    $pattern = Get-UiPattern $control ([System.Windows.Automation.TogglePattern]::Pattern) 'check state'
    return $pattern.Current.ToggleState -eq 'On'
}

function Set-UiChecked {
    param([string]$Window, [string]$Id, [string]$Name, [bool]$Checked)
    $control = Find-UiControl $Window $Id $Name
    $pattern = Get-UiPattern $control ([System.Windows.Automation.TogglePattern]::Pattern) 'toggling'
    $wanted = if ($Checked) { 'On' } else { 'Off' }
    for ($i = 0; $i -lt 3; $i++) {
        if ($pattern.Current.ToggleState -eq $wanted) { return }
        $pattern.Toggle()
        Start-Sleep -Milliseconds 75
    }
    if ($pattern.Current.ToggleState -ne $wanted) { throw "Could not set check state to $wanted." }
}

function Set-UiExpansion {
    param([string]$Window, [string]$Id, [string]$Name, [bool]$Expanded)
    $control = Find-UiControl $Window $Id $Name
    $pattern = Get-UiPattern $control ([System.Windows.Automation.ExpandCollapsePattern]::Pattern) 'expanding'
    if ($Expanded) { $pattern.Expand() } else { $pattern.Collapse() }
}

function Set-UiFocus {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    $control.SetFocus()
}

function Show-UiElement {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name
    $pattern = Get-UiPattern $control ([System.Windows.Automation.ScrollItemPattern]::Pattern) 'scrolling'
    $pattern.ScrollIntoView()
}

function Get-UiDetails {
    param([string]$Window, [string]$Id, [string]$Name)
    $control = Find-UiControl $Window $Id $Name -Optional
    if (!$control) { throw 'Element unavailable.' }
    $info = $control.Current
    [pscustomobject]@{
        Name = $info.Name
        Id = $info.AutomationId
        Type = $info.ControlType.ProgrammaticName
        Enabled = $info.IsEnabled
        Offscreen = $info.IsOffscreen
        Bounds = $info.BoundingRectangle
    }
}

function Test-UiElement {
    param([string]$Window, [string]$Id, [string]$Name)
    return $null -ne (Find-UiControl $Window $Id $Name -Optional)
}

function Wait-UiElement {
    param([string]$Window, [string]$Id, [string]$Name, [int]$Seconds, [switch]$Gone)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ((Test-UiElement $Window $Id $Name) -ne [bool]$Gone) { return }
        Start-Sleep -Milliseconds 150
    } while ($clock.Elapsed.TotalSeconds -lt $Seconds)
    throw "Timed out after $Seconds seconds waiting for '$Id$Name' in '$Window'."
}
#endregion
