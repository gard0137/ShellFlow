# Collect only metadata. Import the OS modules by path so a same-named module in
# the user's module path cannot shadow the built-in version during the build.
$ErrorActionPreference = 'Stop'
$common = 'Verbose','Debug','ErrorAction','WarningAction','InformationAction','ErrorVariable','WarningVariable','InformationVariable','OutVariable','OutBuffer','PipelineVariable'
$catalog = [ordered]@{
    'Microsoft.PowerShell.Management' = '*'
    'Microsoft.PowerShell.Utility' = '*'
    'Microsoft.PowerShell.Core' = '^(Get-Command|Get-Help|Get-Module|Import-Module|New-ModuleManifest|Test-ModuleManifest|Get-Job|Wait-Job|Receive-Job|Remove-Job|Start-Job|Stop-Job|Suspend-Job|Resume-Job|Where-Object|ForEach-Object|Out-Null|Out-Host|Set-StrictMode)$'
    'Microsoft.PowerShell.Archive' = '*'
    'Microsoft.PowerShell.Diagnostics' = '^(Get-|Import-|Export-)'
    'Microsoft.PowerShell.Host' = '*'
    'PrintManagement' = '^(Get-|Suspend-PrintJob|Resume-PrintJob|Restart-PrintJob)'
    'International' = '^(Get-|New-WinUserLanguageList)'
    'ScheduledTasks' = '^Get-ScheduledTask'
    'CimCmdlets' = '^Get-Cim'
    'PnpDevice' = '^Get-'
    'Storage' = '^Get-(Volume|Disk|Partition|PhysicalDisk|StoragePool|StorageJob|VirtualDisk|SupportedFileSystems|DiskImage|FileIntegrity)$'
    'BitsTransfer' = '^(Get-BitsTransfer|Complete-BitsTransfer|Suspend-BitsTransfer|Resume-BitsTransfer|Start-BitsTransfer|Add-BitsFile)$'
}
$lines = foreach ($module in $catalog.Keys) {
    $filter = $catalog[$module]
    try {
        if ($module -ne 'Microsoft.PowerShell.Core') {
            $manifest = Join-Path $PSHOME "Modules\$module\$module.psd1"
            if (!(Test-Path -LiteralPath $manifest)) { continue }
            Import-Module $manifest -DisableNameChecking -ErrorAction Stop
        }
        $commands = Get-Command -CommandType Cmdlet,Function -Module $module | Sort-Object Name
        foreach ($cmd in $commands) {
            if ($filter -ne '*' -and $cmd.Name -notmatch $filter) { continue }
            if ($cmd.Name -notmatch '^[a-z]+-[a-z][a-z0-9]*$') { continue }
            foreach ($set in ($cmd.ParameterSets | Sort-Object IsDefault -Descending)) {
                $fields = foreach ($p in $set.Parameters) {
                    if ($p.Name -in $common) { continue }
                    $choices = @($p.Attributes | Where-Object { $_ -is [Management.Automation.ValidateSetAttribute] } | ForEach-Object { $_.ValidValues })
                    if (!$choices.Count -and $p.ParameterType.IsEnum) { $choices = [Enum]::GetNames($p.ParameterType) }
                    if ($choices.Count -gt 100 -or ($choices -join '') -match '[,|:;\r\n]') { $choices = @() }
                    $p.Name + ':' + $p.ParameterType.Name + ':' + [int]$p.IsMandatory + ':' + ($choices -join ';')
                }
                $cmd.Name + '|' + $set.Name + '|' + ($fields -join ',') + '|' + $module + '|' + $cmd.CommandType
            }
        }
    } catch {
        if ($module -in 'Microsoft.PowerShell.Management','Microsoft.PowerShell.Utility') { throw }
        Write-Warning "Skipping unavailable metadata from $module. $($_.Exception.Message)"
    }
}
$lines | Set-Content -LiteralPath "$PSScriptRoot\..\build\Commands.txt" -Encoding UTF8
