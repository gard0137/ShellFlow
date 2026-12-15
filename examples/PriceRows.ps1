param([Parameter(Mandatory)][object[]]$Items, [double]$Discount = 0)

foreach ($item in $Items) {
    [pscustomobject]@{
        Supply = $item.Supply
        Units = [int]$item.Units
        Total = [Math]::Round([int]$item.Units * [double]$item.Price * (1 - $Discount), 2)
    }
}
