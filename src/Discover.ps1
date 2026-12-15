# Invoked in a fresh Windows PowerShell process. Listing never imports selected modules.
$ErrorActionPreference = 'Stop'
$WarningPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
$outFile = $env:FLOWSHELL_CATALOG
$modules = Get-Module -ListAvailable | Group-Object Name | ForEach-Object { $_.Group[0] }
if (!$env:FLOWSHELL_SELECTION) {
    $modules | Sort-Object Name | ForEach-Object {
        if ($_.Name -match '^[a-z0-9_.-]+$') {
            $_.Name + '|' + $_.Version + '|' + $_.Path + '|' + $_.ExportedCommands.Count
        }
    } | Set-Content -LiteralPath $outFile -Encoding UTF8
    exit 0
}
$common = 'Verbose','Debug','ErrorAction','WarningAction','InformationAction','ErrorVariable','WarningVariable','InformationVariable','OutVariable','OutBuffer','PipelineVariable'
$chosen = Get-Content -LiteralPath $env:FLOWSHELL_SELECTION -Encoding UTF8
$lines = foreach ($path in $chosen) {
    $module = $modules | Where-Object { $_.Path -eq $path } | Select-Object -First 1
    if (!$module) { throw "The module at $path is unavailable. Refresh the list." }
    $loaded = Import-Module -Name $module.Path -PassThru -DisableNameChecking -ErrorAction Stop
    foreach ($command in $loaded.ExportedCommands.Values) {
        if ($command.CommandType -notin 'Cmdlet','Function' -or $command.Name -notmatch '^[a-z][a-z0-9]*-[a-z][a-z0-9]*$') { continue }
        foreach ($set in ($command.ParameterSets | Sort-Object IsDefault -Descending)) {
            if ($set.Name -match '[|\r\n]') { continue }
            $fields = foreach ($p in $set.Parameters) {
                if ($p.Name -in $common -or $p.Name -notmatch '^[a-z_][a-z0-9_]*$') { continue }
                $values = @($p.Attributes | Where-Object { $_ -is [Management.Automation.ValidateSetAttribute] } | ForEach-Object { $_.ValidValues })
                if (!$values.Count -and $p.ParameterType.IsEnum) { $values = [Enum]::GetNames($p.ParameterType) }
                if ($values.Count -gt 100 -or ($values -join '') -match '[,|:;\r\n]') { $values = @() }
                $type = $p.ParameterType.Name -replace '[,|:\r\n]', ''
                $p.Name + ':' + $type + ':' + [int]$p.IsMandatory + ':' + ($values -join ';')
            }
            $command.Name + '|' + $set.Name + '|' + ($fields -join ',') + '|' + $module.Name + '|' + $command.CommandType
        }
    }
}
@($lines) | Set-Content -LiteralPath $outFile -Encoding UTF8
