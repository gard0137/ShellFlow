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
    $resources = @('Studio.xaml','Runtime.ps1','Windows.ps1','Dialogs.ps1','Workbook.ps1','Files.ps1',
        'Activities.txt','Integrations.txt','Browser.ps1','Excel.ps1','Child.ps1','Discover.ps1','PickWeb.ps1') |
        ForEach-Object { "/resource:src\$_,$_" }
    & "$framework\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /out:build\ShellFlow.exe /resource:build\Commands.txt,Commands.txt /resource:examples\Names.ps1,Names.ps1 @resources @($references | ForEach-Object { "/reference:$_" }) @source
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    $sample = Start-Process -FilePath .\build\ShellFlow.exe -ArgumentList '--build-example' -WindowStyle Hidden -Wait -PassThru
    if ($sample.ExitCode -ne 0) { throw 'Could not create SupplyReport.ps1' }
    Write-Host "Built $PSScriptRoot\build\ShellFlow.exe"
} finally { Pop-Location }
