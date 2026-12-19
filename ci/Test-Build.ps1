# Run after Build.ps1 under 64-bit Windows PowerShell 5.1. No interactive desktop required.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $exe = Get-Item -LiteralPath 'build\ShellFlow.exe'
    $info = $exe.VersionInfo
    $version = $info.ProductVersion
    if ($info.ProductName -cne 'ShellFlow' -or $info.OriginalFilename -cne 'ShellFlow.exe' -or
        $version -cnotmatch '^\d+\.\d+\.\d+$' -or $info.FileVersion -cne "$version.0") {
        throw 'Unexpected product name, filename or version in the executable.'
    }
    if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version") {
        throw "Release tag must match v$version."
    }
    if ((Get-AuthenticodeSignature -LiteralPath $exe.FullName).Status -ne 'NotSigned') {
        throw 'The build must produce an unsigned executable before signing.'
    }

    # Check the proposed SignPath configuration against the actual PE resource values.
    [xml]$config = Get-Content -Raw -LiteralPath '.signpath\windows-exe.xml'
    $ns = [Xml.XmlNamespaceManager]::new($config.NameTable)
    $ns.AddNamespace('sp','http://signpath.io/artifact-configuration/v1')
    $path = '/sp:artifact-configuration/sp:zip-file/sp:pe-file'
    $rule = $config.SelectSingleNode($path,$ns)
    if (!$rule -or $rule.GetAttribute('path') -cne $exe.Name -or
        $rule.GetAttribute('original-filename') -cne $info.OriginalFilename -or
        $rule.GetAttribute('product-name') -cne $info.ProductName -or
        $rule.GetAttribute('product-version').Replace('${version}',$version) -cne $version -or
        $rule.GetAttribute('file-version').Replace('${version}',$version) -cne $info.FileVersion -or
        !$rule.SelectSingleNode('sp:authenticode-sign',$ns) -or
        $config.SelectNodes('//sp:authenticode-sign',$ns).Count -ne 1) {
        throw 'Check the SignPath executable restrictions.'
    }

    foreach ($file in Get-ChildItem -Path 'src\*.ps1','examples\*.ps1','ci\*.ps1','Build.ps1','Test.ps1') {
        $tokens=$null
        $errors=$null
        $null = [Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$tokens,[ref]$errors)
        if ($errors.Count) { throw "$($file.Name) failed to parse. $($errors[0].Message)" }
    }

    # Exercise the compiled helper loader and script generator without opening a window.
    $assembly = [Reflection.Assembly]::LoadFile($exe.FullName)
    $workflow = $assembly.GetType('ShellFlow.Workflow',$true)
    $body = [IO.File]::ReadAllText("$root\examples\SupplyReport.steps.txt").TrimEnd().Replace("`r`n","`n")
    $sample = [IO.File]::ReadAllText("$root\examples\SupplyReport.ps1")
    $embedded = $workflow.GetMethod('Wrap').Invoke($null,@($body))
    $reopened = $workflow.GetMethod('Unwrap').Invoke($null,@($sample))
    if ($embedded -cne $sample -or $reopened -cne $body) { throw 'Supply report round trip failed.' }

    $names = & .\examples\Names.ps1 -Names 'C, A, C, B'
    $branches = & .\examples\Branches.ps1
    $items = ' green ','blue' | & .\examples\Pipeline.ps1 -Prefix Color -Uppercase
    $priced = & .\examples\PriceRows.ps1 -Items @([pscustomobject]@{Supply='Pens';Units=4;Price=5}) -Discount 0.1
    if (($names -join ',') -cne 'A,B,C' -or ($branches -join ',') -cne 'first,later,2,later,3' -or
        ($items.Value -join ',') -cne 'GREEN,BLUE' -or $priced.Total -ne 18) {
        throw 'Example workflow results changed.'
    }
    Write-Host "Verified ShellFlow $version, PowerShell syntax, script generation and examples."
    if ($env:GITHUB_OUTPUT) { "version=$version" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append }
} finally { Pop-Location }
