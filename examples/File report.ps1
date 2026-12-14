param(
    [string]$Folder = '.',
    [string]$Filter = '*'
)

$files = @(Get-ChildItem -LiteralPath $Folder -Filter $Filter -File)
$sorted = @($files | Sort-Object -Property 'Name')
$report = @($sorted | Select-Object -Property 'Name', 'Length', 'LastWriteTime')
Write-Output -InputObject $report
