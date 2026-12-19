#region ShellFlow window actions
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase
function Find-FlowWindow {
    param([string]$Title)
    if (!$Title) { throw 'Enter the exact window title.' }
    $match = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $Title)
    $found = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, $match)
    if ($found.Count -gt 1) { throw "Multiple windows have the title '$Title'." }
    if ($found.Count -eq 1) { return $found[0] }
}

function Test-FlowWindow {
    param([string]$Title)
    return $null -ne (Find-FlowWindow $Title)
}

function Wait-FlowWindow {
    param([string]$Title, [int]$Seconds, [switch]$Gone)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ((Test-FlowWindow $Title) -ne [bool]$Gone) { return }
        Start-Sleep -Milliseconds 150
    } while ($clock.Elapsed.TotalSeconds -lt $Seconds)
    throw "Timed out waiting for '$Title'."
}

function Set-FlowWindow {
    param([string]$Title, [string]$Action)
    $window = Find-FlowWindow $Title
    if (!$window) { throw "Window '$Title' was not found." }
    if ($Action -eq 'Focus') { $window.SetFocus(); return }
    $pattern = $null
    if (!$window.TryGetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern, [ref]$pattern)) {
        throw 'The target does not expose window controls.'
    }
    $pattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]$Action)
}

function Add-FlowElementText {
    param([string]$Window, [string]$Id, [string]$Name, [string]$Text)
    $old = Get-UiText $Window $Id $Name
    Set-UiText $Window $Id $Name ($old + $Text)
}

function Wait-FlowElementText {
    param([string]$Window, [string]$Id, [string]$Name, [string]$Text, [int]$Seconds)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $el = Find-UiControl $Window $Id $Name -Optional
        if ($el -and $el.Current.IsEnabled -and ((Get-UiText $Window $Id $Name) -ceq $Text)) { return }
        Start-Sleep -Milliseconds 150
    } while ($clock.Elapsed.TotalSeconds -lt $Seconds)
    throw "Timed out waiting for text in '$Id$Name'."
}

function Select-FlowElementIndex {
    param([string]$Window, [string]$Id, [string]$Name, [int]$Index)
    $options = @(Get-UiItems $Window $Id $Name -Elements)
    if ($Index -lt 0 -or $Index -ge $options.Count) { throw "Item $Index is outside the list." }
    $pattern = Get-UiPattern $options[$Index] ([System.Windows.Automation.SelectionItemPattern]::Pattern) 'selection'
    $pattern.Select()
}
#endregion
