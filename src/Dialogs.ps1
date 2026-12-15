#region FlowShell interactive dialogs
function Show-FlowDialog {
    param([string]$Mode, [string]$Title, [string]$Text, [string]$Initial)
    Add-Type -AssemblyName System.Windows.Forms, Microsoft.VisualBasic
    switch ($Mode) {
        'Message' { [void][Windows.Forms.MessageBox]::Show($Text, $Title); return }
        'Confirm' { return [Windows.Forms.MessageBox]::Show($Text, $Title, 'YesNo', 'Question') -eq 'Yes' }
        'Text' { return [Microsoft.VisualBasic.Interaction]::InputBox($Text, $Title, $Initial) }
        'Folder' {
            $dialog = [Windows.Forms.FolderBrowserDialog]::new()
            $dialog.Description = $Title
        }
        'Save' {
            $dialog = [Windows.Forms.SaveFileDialog]::new()
            $dialog.FileName = $Initial
            $dialog.Title = $Title
        }
        default {
            $dialog = [Windows.Forms.OpenFileDialog]::new()
            $dialog.Multiselect = $Mode -eq 'Multiple'
            $dialog.Title = $Title
            if ($Text) { $dialog.Filter = "Matching files|$Text|All files|*.*" }
        }
    }
    try {
        if ($dialog.ShowDialog() -ne 'OK') { return }
        if ($Mode -eq 'Folder') { return $dialog.SelectedPath }
        if ($Mode -eq 'Multiple') { return $dialog.FileNames }
        return $dialog.FileName
    } finally { $dialog.Dispose() }
}
#endregion
