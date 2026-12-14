# Run with Windows PowerShell 5.1 on an interactive desktop.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') {
    & powershell.exe -NoProfile -STA -File $PSCommandPath
    exit $LASTEXITCODE
}
Set-Location -LiteralPath $PSScriptRoot
$dir = New-Item -ItemType Directory -Force -Path '.test'
Set-Content -LiteralPath '.test\run.txt' -Value 'FlowShell integration tests'
Add-Type -AssemblyName PresentationFramework
$target = [Windows.Markup.XamlReader]::Parse(@'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
 Width="230" Height="154" Left="10" Top="110" WindowStyle="None" Topmost="True" ShowActivated="False">
 <StackPanel Margin="8">
  <TextBlock Text="FlowShell picker test" Height="26"/>
  <TextBox Name="Field" Height="34" />
  <Button Name="Accept" Height="34" Content="Apply"/>
  <TextBlock Name="Result"/>
 </StackPanel>
</Window>
'@)
$target.Title = "FlowShell picker test $PID"
$target.FindName('Accept').Add_Click({$target.FindName('Result').Text = $target.FindName('Field').Text})
$target.Show()
$env:FLOWSHELL_TEST_TARGET = $target.Title
try {
    $app = Start-Process -FilePath .\FlowShell.exe -ArgumentList '--test .test' -WindowStyle Hidden -PassThru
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
    Remove-Item Env:FLOWSHELL_TEST_TARGET -ErrorAction SilentlyContinue
}
