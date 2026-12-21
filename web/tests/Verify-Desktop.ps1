# Syntax and desktop import checks only. Never run a generated script.
param([string]$DesktopExe)
$ErrorActionPreference = 'Stop'
if ($DesktopExe) {
    $assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $DesktopExe).Path)
    $workflow = $assembly.GetType('ShellFlow.Workflow', $true)
}
foreach ($name in 'all-activities','nested','browser') {
    $path = Join-Path $PSScriptRoot "..\.test\$name.ps1"
    $text = [IO.File]::ReadAllText($path)
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseInput($text,[ref]$tokens,[ref]$errors)
    if ($errors.Count) { throw "$name - $($errors -join ', ')" }
    if ($DesktopExe) {
        $body = $workflow.GetMethod('Unwrap').Invoke($null,@($text))
        $document = $workflow.GetMethod('Parse').Invoke($null,@($body))
        if ($body.Contains('#region ShellFlow') -or $body.Contains('# ShellFlow browser lifetime')) {
            throw "Failed to remove helper code from $name"
        }
        $wrapped = $workflow.GetMethod('Wrap').Invoke($null,@($body))
        if ($wrapped -cne $text) { throw "Desktop wrapper differs for $name" }
        Write-Output "$name verified with $($document.Steps.Count) top-level desktop steps"
    } else { Write-Output "$name syntax OK" }
}
