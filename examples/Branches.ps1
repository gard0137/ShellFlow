foreach ($item in 1..3) {
    if ($item -eq 1) {
        Write-Output -InputObject 'first'
    } else {
        Write-Output -InputObject 'later'
        Write-Output -InputObject $item
    }
}
