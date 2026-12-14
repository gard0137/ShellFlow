# Generate design-time metadata using only the two built-in modules in Windows PowerShell.
$ErrorActionPreference = 'Stop'
$common = 'Verbose','Debug','ErrorAction','WarningAction','InformationAction','ErrorVariable','WarningVariable','InformationVariable','OutVariable','OutBuffer','PipelineVariable'
$modules = 'Microsoft.PowerShell.Management','Microsoft.PowerShell.Utility'
foreach ($module in $modules) {
    Import-Module (Join-Path $PSHOME "Modules\$module\$module.psd1")
}
$lines = foreach ($cmd in (Get-Command -CommandType Cmdlet -Module $modules | Sort-Object Name)) {
    foreach ($set in ($cmd.ParameterSets | Sort-Object IsDefault -Descending)) {
        $fields = foreach ($p in $set.Parameters) {
            if ($p.Name -in $common) { continue }
            $p.Name + ':' + $p.ParameterType.Name + ':' + [int]$p.IsMandatory
        }
        $cmd.Name + '|' + $set.Name + '|' + ($fields -join ',')
    }
}
$lines | Set-Content -LiteralPath "$PSScriptRoot\..\build\Commands.txt" -Encoding UTF8
