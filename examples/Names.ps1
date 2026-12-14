param(
    [string]$Names = 'Alex,Sam,Alex,Jo,Sam',
    [string]$Separator = ','
)

$items = @([string]$Names -split [regex]::Escape($Separator))
$clean = @($items | ForEach-Object { $_.Trim() })
$unique = @($clean | Sort-Object -Unique)
Write-Output -InputObject $unique
