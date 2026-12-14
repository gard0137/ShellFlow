param(
    [string]$Prefix = 'Item',
    [switch]$Uppercase
)

$items = @($input)
foreach ($item in $items) {
    $value = ([string]$item).Trim()
    if ($Uppercase) {
        $value = $value.ToUpperInvariant()
    }
    [pscustomobject]@{ Label = $Prefix; Value = $value }
}
