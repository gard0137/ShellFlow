#region FlowShell file waits
function Wait-FlowFile {
    param([string]$Path, [int]$Seconds, [switch]$Gone)
    if (!$Path) { throw 'Provide a file path.' }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ((Test-Path -LiteralPath $Path -PathType Leaf -ErrorAction Stop) -ne [bool]$Gone) { return }
        Start-Sleep -Milliseconds 150
    } while ($clock.Elapsed.TotalSeconds -lt $Seconds)
    throw "Timed out waiting for file '$Path'."
}
#endregion
