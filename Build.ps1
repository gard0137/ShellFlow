$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$automation = [System.IO.Directory]::GetFiles("$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Management.Automation", 'System.Management.Automation.dll', 'AllDirectories')[0]
$references = @("$framework\System.Xaml.dll", $automation)
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes') {
    $references += "$wpf\$name.dll"
}
Push-Location $PSScriptRoot
try {
    $source = (Get-ChildItem -Path 'src\*.cs').FullName
    & "$framework\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /out:FlowShell.exe /resource:src\Studio.xaml,Studio.xaml /resource:src\Runtime.ps1,Runtime.ps1 @($references | ForEach-Object { "/reference:$_" }) @source
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Write-Host "Built $PSScriptRoot\FlowShell.exe"
} finally { Pop-Location }
