# Package only reviewed files. Never include the entire build folder or local recordings.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'build'
$exe = Join-Path $build 'ShellFlow.exe'
$zip = Join-Path $build 'ShellFlow-win-x64.zip'
$files = [ordered]@{
    'ShellFlow.exe' = $exe
    'LICENSE.txt' = "$root\LICENSE"
    'START-HERE.txt' = "$root\ci\START-HERE.txt"
    'PRIVACY.md' = "$root\PRIVACY.md"
    'CODE_SIGNING.md' = "$root\CODE_SIGNING.md"
}
foreach ($name in 'Branches.ps1','catalog.html','File report.ps1','Names.ps1','Pipeline.ps1','PriceRows.ps1','SupplyReport.ps1') {
    $files["examples/$name"] = "$root\examples\$name"
}
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$tmp = Join-Path $build ([IO.Path]::GetRandomFileName())
try {
    $archive = [IO.Compression.ZipFile]::Open($tmp,'Create')
    try {
        foreach ($name in $files.Keys) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$files[$name],$name)
        }
    } finally { $archive.Dispose() }

    $archive = [IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw 'Unexpected archive contents.' }
        foreach ($name in $files.Keys) {
            $stream = $archive.GetEntry($name).Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash -LiteralPath $files[$name] -Algorithm SHA256).Hash) {
                throw "Archive mismatch for $name."
            }
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $tmp -Destination $zip -Force
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
}
Get-FileHash -Algorithm SHA256 -LiteralPath $exe,$zip | ForEach-Object {
    $_.Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($_.Path)
} | Set-Content -LiteralPath "$build\SHA256SUMS.txt" -Encoding Ascii
Get-Content -LiteralPath "$build\SHA256SUMS.txt"
