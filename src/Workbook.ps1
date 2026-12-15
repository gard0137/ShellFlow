#region FlowShell spreadsheet tables
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

function Read-FlowPart {
    param($Zip, [string]$Part)
    $entry = $Zip.GetEntry($Part)
    if (!$entry) { throw "Missing workbook component '$Part'." }
    if ($entry.Length -gt 32MB) { throw 'This worksheet is too large for the table reader.' }
    $stream = $entry.Open()
    try {
        $settings = [Xml.XmlReaderSettings]::new()
        $settings.DtdProcessing = 'Prohibit'
        $settings.XmlResolver = $null
        $settings.MaxCharactersInDocument = 32MB
        $reader = [Xml.XmlReader]::Create($stream, $settings)
        $doc = [Xml.XmlDocument]::new()
        $doc.XmlResolver = $null
        $doc.Load($reader)
        return $doc
    } finally { $stream.Dispose() }
}

function Read-FlowWorkbook {
    param([string]$Path, [string]$Sheet, [switch]$List, [string]$Cell)
    $ErrorActionPreference = 'Stop'
    $file = (Get-Item -LiteralPath $Path).FullName
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $book = Read-FlowPart $zip 'xl/workbook.xml'
        $sheets = $book.SelectNodes("//*[local-name()='sheets']/*[local-name()='sheet']")
        if ($List) { foreach ($tab in $sheets) { $tab.GetAttribute('name') }; return }
        $selected = $sheets[0]
        if ($Sheet) { $selected = $sheets | Where-Object { $_.GetAttribute('name') -eq $Sheet } | Select-Object -First 1 }
        if (!$selected) { throw "Sheet '$Sheet' not found." }
        $id = $selected.GetAttribute('id','http://schemas.openxmlformats.org/officeDocument/2006/relationships')
        $relations = Read-FlowPart $zip 'xl/_rels/workbook.xml.rels'
        $rel = $relations.DocumentElement.ChildNodes | Where-Object { $_.GetAttribute('Id') -eq $id } | Select-Object -First 1
        if (!$id -or !$rel -or $rel.GetAttribute('TargetMode') -eq 'External') { throw 'Expected an embedded worksheet.' }
        $part = [uri]::new([uri]'https://workbook.invalid/xl/workbook.xml', $rel.GetAttribute('Target')).AbsolutePath.TrimStart('/')
        $xml = Read-FlowPart $zip $part
        $shared = @()
        if ($zip.GetEntry('xl/sharedStrings.xml')) {
            $strings = Read-FlowPart $zip 'xl/sharedStrings.xml'
            $shared = @($strings.DocumentElement.ChildNodes | ForEach-Object { $_.InnerText })
        }
        $headers = [ordered]@{}
        $seen = @{}
        foreach ($row in $xml.SelectNodes("//*[local-name()='sheetData']/*[local-name()='row']")) {
            $values = [ordered]@{}
            foreach ($c in $row.SelectNodes("*[local-name()='c']")) {
                $ref = $c.GetAttribute('r')
                if ($Cell -and $ref -ne $Cell) { continue }
                $v = $c.SelectSingleNode("*[local-name()='v']").InnerText
                switch ($c.GetAttribute('t')) {
                    's' { $v = $shared[[int]$v] }
                    'inlineStr' { $v = $c.SelectSingleNode("*[local-name()='is']").InnerText }
                    'b' { $v = $v -eq '1' }
                    { $_ -eq '' -or $_ -eq 'n' } {
                        if ($null -ne $v -and $v.Length) { $v = [double]::Parse($v, [Globalization.CultureInfo]::InvariantCulture) }
                    }
                }
                if ($Cell) { return $v }
                $column = $ref -replace '\d+$',''
                if ($column) { $values[$column] = $v }
            }
            if (!$values.Count) { continue }
            if (!$headers.Count) {
                foreach ($column in $values.Keys) {
                    $name = [string]$values[$column]
                    if (!$name.Trim()) { $name = "Column$column" }
                    while ($seen.ContainsKey($name)) { $name += '_' }
                    $headers[$column] = $name
                    $seen[$name] = $true
                }
            } else {
                $record = [ordered]@{}
                foreach ($column in $headers.Keys) { $record[$headers[$column]] = $values[$column] }
                [pscustomobject]$record
            }
        }
    } finally { $zip.Dispose() }
}

function Write-FlowPart {
    param($Zip, [string]$Part, [string]$Xml)
    $writer = [IO.StreamWriter]::new($Zip.CreateEntry($Part).Open(), [Text.UTF8Encoding]::new($false))
    try { $writer.Write($Xml) } finally { $writer.Dispose() }
}

function Write-FlowWorkbook {
    param([string]$Path, [string]$Sheet, [object[]]$Rows)
    $ErrorActionPreference = 'Stop'
    if (!$Rows.Count -or !$Rows[0]) { throw 'Supply at least one object with named columns.' }
    if (!$Sheet -or $Sheet.Length -gt 31 -or $Sheet -match '[:\\/?*\[\]]') { throw 'Invalid worksheet name.' }
    if ($Path -notmatch '\.xlsx$') { throw 'Choose a new .xlsx file.' }
    $columns = if ($Rows[0] -is [Collections.IDictionary]) { @($Rows[0].Keys) } else { @($Rows[0].PSObject.Properties.Name) }
    $columns = @($columns)
    if (!$columns.Count -or $columns.Count -gt 16384 -or $Rows.Count -gt 1048575) { throw 'Invalid worksheet dimensions.' }
    $file = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    $dir = [IO.Path]::GetDirectoryName($file)
    $tmp = [IO.Path]::Combine($dir, [IO.Path]::GetRandomFileName())
    $zip = [IO.Compression.ZipFile]::Open($tmp, [IO.Compression.ZipArchiveMode]::Create)
    $ns = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
    $rels = 'http://schemas.openxmlformats.org/package/2006/relationships'
    $office = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
    try {
        Write-FlowPart $zip '[Content_Types].xml' '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>'
        Write-FlowPart $zip '_rels/.rels' ('<Relationships xmlns="{0}"><Relationship Id="rId1" Type="{1}/officeDocument" Target="xl/workbook.xml"/></Relationships>' -f $rels,$office)
        Write-FlowPart $zip 'xl/workbook.xml' ('<workbook xmlns="{0}" xmlns:r="{1}"><sheets><sheet name="{2}" sheetId="1" r:id="rId1"/></sheets></workbook>' -f $ns,$office,[Security.SecurityElement]::Escape($Sheet))
        Write-FlowPart $zip 'xl/_rels/workbook.xml.rels' ('<Relationships xmlns="{0}"><Relationship Id="rId1" Type="{1}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>' -f $rels,$office)
        $letters = foreach ($n in 1..$columns.Count) {
            $key = ''
            while ($n -gt 0) {
                $n--
                $key = [char](65 + ($n % 26)) + $key
                $n = [int][Math]::Floor($n/26)
            }
            $key
        }
        $letters = @($letters)
        $stream = $zip.CreateEntry('xl/worksheets/sheet1.xml').Open()
        $writer = [Xml.XmlWriter]::Create($stream)
        try {
            $writer.WriteStartElement('worksheet',$ns)
            $writer.WriteStartElement('sheetData',$ns)
            for ($i=0; $i -le $Rows.Count; $i++) {
                $writer.WriteStartElement('row',$ns)
                $writer.WriteAttributeString('r',[string]($i+1))
                for ($j=0; $j -lt $columns.Count; $j++) {
                    $name = $columns[$j]
                    $value = if (!$i) { $name } elseif ($Rows[$i-1] -is [Collections.IDictionary]) { $Rows[$i-1][$name] } else { $Rows[$i-1].$name }
                    if ($null -eq $value) { continue }
                    $writer.WriteStartElement('c',$ns)
                    $writer.WriteAttributeString('r',($letters[$j]+($i+1)))
                    if ($value -is [bool]) {
                        $writer.WriteAttributeString('t','b')
                        $writer.WriteElementString('v',$ns,[string][int]$value)
                    } elseif ($value -is [int] -or $value -is [long] -or $value -is [double] -or $value -is [decimal]) {
                        $writer.WriteElementString('v',$ns,$value.ToString([Globalization.CultureInfo]::InvariantCulture))
                    } else {
                        $writer.WriteAttributeString('t','inlineStr')
                        $writer.WriteStartElement('is',$ns)
                        $writer.WriteStartElement('t',$ns)
                        $writer.WriteAttributeString('xml','space',$null,'preserve')
                        $writer.WriteString([string]$value)
                        $writer.WriteEndElement()
                        $writer.WriteEndElement()
                    }
                    $writer.WriteEndElement()
                }
                $writer.WriteEndElement()
            }
            $writer.WriteEndElement()
            $writer.WriteEndElement()
        } finally { $writer.Dispose(); $stream.Dispose() }
        $zip.Dispose()
        [IO.File]::Move($tmp,$file)
    } finally {
        $zip.Dispose()
        if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
    }
}
#endregion
