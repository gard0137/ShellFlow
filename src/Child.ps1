#region ShellFlow child workflows
function Invoke-FlowChild {
    [CmdletBinding()]
    param([string]$Path, [hashtable]$Arguments = @{}, [object]$Pipeline)
    $ErrorActionPreference = 'Stop'
    if (!$Path -or [IO.Path]::GetExtension($Path) -ine '.ps1') { throw 'Select a PowerShell workflow (.ps1).' }
    if (![IO.Path]::IsPathRooted($Path)) { $Path = Join-Path $PSScriptRoot $Path }
    $childPath = (Get-Item -LiteralPath $Path -ErrorAction Stop).FullName
    if ($childPath -eq $PSCommandPath -or $childPath -in @($__flowAncestors)) { throw "Recursive workflow call to $childPath." }
    $__flowAncestors = @($__flowAncestors) + $PSCommandPath
    if ($__flowAncestors.Count -gt 32) { throw 'Workflow nesting exceeds 32 levels.' }
    if ($null -eq $Pipeline) { & $childPath @Arguments }
    else { $Pipeline | & $childPath @Arguments }
}
#endregion
