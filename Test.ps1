# Run with Windows PowerShell 5.1 on an interactive desktop.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') {
    & powershell.exe -NoProfile -STA -File $PSCommandPath
    exit $LASTEXITCODE
}
Set-Location -LiteralPath $PSScriptRoot
$dir = New-Item -ItemType Directory -Force -Path '.test'
Set-Content -LiteralPath '.test\run.txt' -Value 'ShellFlow integration tests'
Add-Type -AssemblyName PresentationFramework
$target = [Windows.Markup.XamlReader]::Parse(@'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
 Width="230" Height="490" Left="10" Top="110" WindowStyle="None" Topmost="True" ShowActivated="False">
 <StackPanel Margin="8">
  <TextBlock Text="ShellFlow picker test" Height="26"/>
  <TextBox Name="Field" Height="34" />
  <Button Name="Accept" Height="34" Content="Apply"/>
  <TextBlock Name="Result" Height="24"/>
  <ListBox Name="Options"><ListBoxItem>Red</ListBoxItem><ListBoxItem>Green</ListBoxItem></ListBox>
  <CheckBox Name="Enabled" Content="Enabled"/>
  <ComboBox Name="Cities"><ComboBoxItem>Ottawa</ComboBoxItem><ComboBoxItem>Toronto</ComboBoxItem></ComboBox>
  <DataGrid Name="Records" AutoGenerateColumns="False" IsReadOnly="True" Height="110">
   <DataGrid.Columns><DataGridTextColumn Header="Process" Binding="{Binding ProcessName}"/></DataGrid.Columns>
  </DataGrid>
 </StackPanel>
</Window>
'@)
$target.Title = "ShellFlow picker test $PID"
# The test drives this window through UI Automation. Keep typing on the desktop
# from changing the fixture while the recorder checks the exact event values.
$target.Add_PreviewTextInput({ param($sender,$eventArgs) $eventArgs.Handled = $true })
$target.Add_PreviewKeyDown({ param($sender,$eventArgs) $eventArgs.Handled = $true })
$target.FindName('Accept').Add_Click({$target.FindName('Result').Text = $target.FindName('Field').Text})
$target.FindName('Records').ItemsSource = [System.Diagnostics.Process[]]@([Diagnostics.Process]::GetCurrentProcess())
$target.Show()
$env:SHELLFLOW_TEST_TARGET = $target.Title
try {
    $app = Start-Process -FilePath .\build\ShellFlow.exe -ArgumentList '--test .test' -WindowStyle Hidden -PassThru
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(100)
    $timer.Add_Tick({ if ($app.HasExited) { $timer.Stop(); $target.Close() } })
    $timer.Start()
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $target.Add_Closed({ $frame.Continue = $false })
    [Windows.Threading.Dispatcher]::PushFrame($frame)
    Get-Content -LiteralPath '.test\run.txt'
    if ($app.ExitCode -ne 0) {
        Get-Content -LiteralPath '.test\failure.txt'
        throw 'Editor checks failed'
    }
    if ($target.FindName('Result').Text -ne 'External test') { throw 'External window did not receive the actions.' }
    Write-Host 'External actions verified.'
} finally {
    $target.Close()
    Remove-Item Env:SHELLFLOW_TEST_TARGET -ErrorAction SilentlyContinue
}
