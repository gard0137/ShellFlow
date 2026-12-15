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
    $null = New-Item -ItemType Directory -Force -Path build
    & powershell.exe -NoProfile -NonInteractive -File .\src\Commands.ps1
    if ($LASTEXITCODE -ne 0) { throw 'Could not read Windows PowerShell cmdlets.' }
    $source = (Get-ChildItem -Path 'src\*.cs').FullName
    & "$framework\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /out:build\FlowShell.exe /resource:build\Commands.txt,Commands.txt /resource:src\Activities.txt,Activities.txt /resource:examples\Names.ps1,Names.ps1 /resource:src\Studio.xaml,Studio.xaml /resource:src\Runtime.ps1,Runtime.ps1 /resource:src\Windows.ps1,Windows.ps1 /resource:src\Dialogs.ps1,Dialogs.ps1 /resource:src\Workbook.ps1,Workbook.ps1 /resource:src\Files.ps1,Files.ps1 @($references | ForEach-Object { "/reference:$_" }) @source
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Write-Host "Built $PSScriptRoot\build\FlowShell.exe"
} finally { Pop-Location }
