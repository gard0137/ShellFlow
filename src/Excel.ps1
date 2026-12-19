#region ShellFlow Excel editing
function Edit-FlowExcel {
    [CmdletBinding()]
    param([string]$Path, [string]$Sheet, [string]$Action, [string]$Address='A1', $Value)
    $ErrorActionPreference = 'Stop'
    $ns = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
    $office = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
    function SavePart($Name,$Doc) {
        $old = $zip.GetEntry($Name)
        if ($old) { $old.Delete() }
        $stream = $zip.CreateEntry($Name).Open()
        try { $Doc.Save($stream) } finally { $stream.Dispose() }
    }
    function AddPart($Name,$Kind) {
        $rel = $rels.CreateElement('Relationship',$rels.DocumentElement.NamespaceURI)
        $id = 'rId'+[guid]::NewGuid().ToString('N')
        $rel.SetAttribute('Id',$id)
        $rel.SetAttribute('Type',"$office/$Kind")
        $rel.SetAttribute('Target',$Name.Substring(3))
        [void]$rels.DocumentElement.AppendChild($rel)
        $types = Read-FlowPart $zip '[Content_Types].xml'
        $item = $types.CreateElement('Override',$types.DocumentElement.NamespaceURI)
        $item.SetAttribute('PartName',"/$Name")
        $item.SetAttribute('ContentType',"application/vnd.openxmlformats-officedocument.spreadsheetml.$Kind+xml")
        [void]$types.DocumentElement.AppendChild($item)
        SavePart '[Content_Types].xml' $types
        SavePart 'xl/_rels/workbook.xml.rels' $rels
        return $id
    }
    function ChildNode($Parent,$Name) {
        $Parent.SelectSingleNode("*[local-name()='$Name']")
    }
    function InsertNode($Parent,$Name,$After) {
        $node = ChildNode $Parent $Name
        if (!$node) {
            $node = $Parent.OwnerDocument.CreateElement($Name,$ns)
            $next = $null
            foreach ($candidate in $Parent.ChildNodes) {
                if ($candidate.LocalName -notin $After) { $next=$candidate; break }
            }
            [void]$Parent.InsertBefore($node,$next)
        }
        return $node
    }
    function Column($Ref) {
        $n = 0
        foreach ($ch in ($Ref.ToUpperInvariant() -replace '\d+$','').ToCharArray()) { $n = $n*26+[int]$ch-64 }
        if ($n -lt 1 -or $n -gt 16384) { throw "Invalid column $Ref." }
        return $n
    }
    function Letter([int]$Index) {
        if ($Index -lt 1 -or $Index -gt 16384) { throw 'Column out of bounds.' }
        $name = ''
        while ($Index) {
            $Index--
            $name = [char](65+$Index%26)+$name
            $Index = [Math]::Floor($Index/26)
        }
        return $name
    }
    function CellAt([int]$X,[int]$Y) {
        if ($Y -lt 1 -or $Y -gt 1048576) { throw "Invalid row $Y." }
        $ref = (Letter $X)+$Y
        if (!$rows[$Y]) {
            $new = $xml.CreateElement('row',$ns)
            $new.SetAttribute('r',[string]$Y)
            $next = $null
            if ($Y -lt $state.Last) {
                foreach ($r in $data.ChildNodes) { if ([int]$r.GetAttribute('r') -gt $Y) { $next=$r; break } }
            }
            [void]$data.InsertBefore($new,$next)
            $rows[$Y]=$new
            $state.Last=[Math]::Max($Y,$state.Last)
        }
        $row = $rows[$Y]
        if (!$cells.ContainsKey($ref)) {
            $cell = $xml.CreateElement('c',$ns)
            $cell.SetAttribute('r',$ref)
            $next = $null
            foreach ($other in $row.ChildNodes) {
                if ($other.LocalName -ne 'c' -or (Column $other.GetAttribute('r')) -gt $X) { $next=$other; break }
            }
            [void]$row.InsertBefore($cell,$next)
            $cells[$ref]=$cell
        }
        return $cells[$ref]
    }
    function PutValue($X,$Y,$Item,$Kind) {
        $cell = CellAt $X $Y
        while ($cell.HasChildNodes) { [void]$cell.RemoveChild($cell.FirstChild) }
        $cell.RemoveAttribute('t')
        if ($null -eq $Item) { return }
        if ($Kind -eq 'Formula') {
            $f = $xml.CreateElement('f',$ns)
            $f.InnerText = ([string]$Item).TrimStart('=')
            if (!$f.InnerText) { throw 'Enter a formula.' }
            [void]$cell.AppendChild($f)
        } elseif ($Kind -eq 'Number' -or ($Kind -ne 'Write' -and ($Item -is [bool] -or $Item -is [int] -or $Item -is [long] -or $Item -is [decimal] -or $Item -is [double]))) {
            $v = $xml.CreateElement('v',$ns)
            if ($Item -is [bool]) { $cell.SetAttribute('t','b'); $v.InnerText=[string][int]$Item }
            else {
                $number = [double]$Item
                if ([double]::IsInfinity($number) -or [double]::IsNaN($number)) { throw 'Expected a finite number.' }
                $v.InnerText = $number.ToString('R',[Globalization.CultureInfo]::InvariantCulture)
            }
            [void]$cell.AppendChild($v)
        } else {
            $cell.SetAttribute('t','inlineStr')
            $inline = $xml.CreateElement('is',$ns)
            $t = $xml.CreateElement('t',$ns)
            $space = $xml.CreateAttribute('xml','space','http://www.w3.org/XML/1998/namespace')
            $space.Value = 'preserve'
            [void]$t.Attributes.Append($space)
            $t.InnerText = [string]$Item
            [void]$inline.AppendChild($t)
            [void]$cell.AppendChild($inline)
        }
    }
    function StyleIndex($Style) {
        if ($Style -notin 'Header','Bold','Currency','Percent','Date','Normal') { throw "Unknown style '$Style'." }
        if ($Style -eq 'Normal') { return 0 }
        if ($zip.GetEntry('xl/styles.xml')) { $styles = Read-FlowPart $zip 'xl/styles.xml' }
        else {
            $null = AddPart 'xl/styles.xml' 'styles'
            $styles = [xml]("<styleSheet xmlns='$ns'>"+'<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>')
        }
        function StyleEntry($Group,$Tag,$Content) {
            $parent = ChildNode $styles.DocumentElement $Group
            $new = $styles.CreateElement($Tag,$ns)
            $new.InnerXml=$Content
            $i=0
            foreach ($node in $parent.ChildNodes) {
                if ($node.OuterXml -ceq $new.OuterXml) { return $i }
                $i++
            }
            [void]$parent.AppendChild($new)
            $parent.SetAttribute('count',[string]($i+1))
            return $i
        }
        $font=0; $fill=0; $fmt=0
        switch ($Style) {
            Header {
                $font = StyleEntry fonts font '<b/><color rgb="FFFFFFFF"/>'
                $fill = StyleEntry fills fill '<patternFill patternType="solid"><fgColor rgb="FF126B62"/><bgColor indexed="64"/></patternFill>'
            }
            Bold { $font = StyleEntry fonts font '<b/>' }
            Percent { $fmt=10 }
            Date { $fmt=14 }
            Currency { $fmt=7 }
        }
        $group = ChildNode $styles.DocumentElement 'cellXfs'
        $xf = $styles.CreateElement('xf',$ns)
        $attrs = [ordered]@{numFmtId=$fmt;fontId=$font;fillId=$fill;borderId=0;xfId=0;applyNumberFormat=1;applyFont=1;applyFill=1}
        foreach ($key in $attrs.Keys) { $xf.SetAttribute($key,[string]$attrs[$key]) }
        $index = 0
        foreach ($existing in $group.ChildNodes) {
            if ($existing.OuterXml -ceq $xf.OuterXml) { return $index }
            $index++
        }
        [void]$group.AppendChild($xf)
        $group.SetAttribute('count',[string]($index+1))
        SavePart 'xl/styles.xml' $styles
        return $index
    }

    $file = (Get-Item -LiteralPath $Path).FullName
    if ($file -notmatch '\.xlsx$') { throw 'Choose an existing .xlsx workbook.' }
    $readOnly = $Action -in 'ReadFormula','LastRow'
    $tmp = Join-Path ([IO.Path]::GetDirectoryName($file)) ([IO.Path]::GetRandomFileName())
    if (!$readOnly) { [IO.File]::Copy($file,$tmp) }
    try {
        $zip = if ($readOnly) { [IO.Compression.ZipFile]::OpenRead($file) } else { [IO.Compression.ZipFile]::Open($tmp,'Update') }
        try {
            $book = Read-FlowPart $zip 'xl/workbook.xml'
            $rels = Read-FlowPart $zip 'xl/_rels/workbook.xml.rels'
            $tabs = ChildNode $book.DocumentElement 'sheets'
            $tab = $tabs.FirstChild
            if ($Sheet) { $tab = $tabs.ChildNodes | Where-Object { $_.GetAttribute('name') -eq $Sheet } | Select-Object -First 1 }
            if ($Action -eq 'Add') {
                if (ChildNode $book.DocumentElement 'workbookProtection') { throw 'This workbook is protected.' }
                if ($tab -or !$Sheet.Trim() -or $Sheet.Length -gt 31 -or $Sheet -match '[:\\/?*\[\]]|^''|''$') { throw "Invalid or duplicate sheet '$Sheet'." }
                $n = 1
                foreach ($t in $tabs.ChildNodes) { $n = [Math]::Max($n,1+[int]$t.GetAttribute('sheetId')) }
                while ($zip.GetEntry("xl/worksheets/sheet$n.xml")) { $n++ }
                $part = "xl/worksheets/sheet$n.xml"
                $id = AddPart $part 'worksheet'
                $new = $book.CreateElement('sheet',$ns)
                $new.SetAttribute('name',$Sheet)
                $new.SetAttribute('sheetId',[string]$n)
                [void]$new.SetAttribute('id',$office,$id)
                [void]$tabs.AppendChild($new)
                SavePart 'xl/workbook.xml' $book
                Write-FlowPart $zip $part "<worksheet xmlns='$ns'><sheetData/></worksheet>"
            } else {
                if (!$tab) { throw "Sheet '$Sheet' not found." }
                $id = $tab.GetAttribute('id',$office)
                $rel = $rels.DocumentElement.ChildNodes | Where-Object { $_.GetAttribute('Id') -eq $id } | Select-Object -First 1
                if (!$rel -or $rel.GetAttribute('Type') -ne "$office/worksheet" -or $rel.GetAttribute('TargetMode') -eq 'External') { throw 'Expected an embedded worksheet.' }
                $part = [uri]::new([uri]'https://workbook.invalid/xl/workbook.xml',$rel.GetAttribute('Target')).AbsolutePath.TrimStart('/')
                $xml = Read-FlowPart $zip $part
                $root = $xml.DocumentElement
                $data = ChildNode $root 'sheetData'
                if (!$data -or $root.NamespaceURI -ne $ns) { throw 'Unsupported worksheet format.' }
                if (!$readOnly -and (ChildNode $root 'sheetProtection')) { throw 'This worksheet is protected.' }
                $rows=@{}; $cells=@{}; $state=@{Last=0}
                foreach ($row in $data.ChildNodes) {
                    $r = [int]$row.GetAttribute('r')
                    $rows[$r]=$row
                    $state.Last=[Math]::Max($r,$state.Last)
                    foreach ($c in $row.ChildNodes) { $cells[$c.GetAttribute('r')]=$c }
                }
                $Address=$Address.ToUpperInvariant()
                if ($Action -eq 'Width') { $Address+='1' }
                if ($Address -notmatch '^([A-Z]{1,3})([1-9]\d{0,6})(?::([A-Z]{1,3})([1-9]\d{0,6}))?$') { throw "Invalid address '$Address'." }
                $x=Column $Matches[1]; $y=[int]$Matches[2]; $right=$x; $bottom=$y
                if ($Matches[3]) {
                    if ($Action -notin 'Format','Filter','Clear') { throw 'Enter a single cell.' }
                    $right=Column $Matches[3]; $bottom=[int]$Matches[4]
                }
                if ($right -lt $x -or $bottom -lt $y -or $bottom -gt 1048576) { throw 'Invalid cell range.' }
                $prior = @('sheetPr','dimension','sheetViews','sheetFormatPr')
                switch ($Action) {
                    LastRow { return $state.Last }
                    ReadFormula { if ($cells[$Address]) { return (ChildNode $cells[$Address] 'f').InnerText }; return }
                    { $_ -in 'Write','Number','Formula' } { PutValue $x $y $Value $Action }
                    { $_ -in 'Append','Table' } {
                        $items = @($Value)
                        if (!$items.Count -or $null -eq $items[0]) { throw 'Supply rows with named columns.' }
                        $names = @($(if ($items[0] -is [Collections.IDictionary]) { $items[0].Keys } else { $items[0].PSObject.Properties.Name }))
                        $columns = [ordered]@{}
                        if ($Action -eq 'Append' -and $state.Last) {
                            $strings=@()
                            if ($zip.GetEntry('xl/sharedStrings.xml')) {
                                $strings=@((Read-FlowPart $zip 'xl/sharedStrings.xml').DocumentElement.ChildNodes | ForEach-Object { $_.InnerText })
                            }
                            foreach ($c in $data.FirstChild.ChildNodes) {
                                $name=$c.InnerText
                                if ($c.GetAttribute('t') -eq 's') { $name=$strings[[int]$name] }
                                if (!$name -or $columns.Contains($name)) { throw 'Append needs unique, nonempty column headers.' }
                                $columns[$name]=Column $c.GetAttribute('r')
                            }
                            $y=$state.Last+1
                        } else {
                            foreach ($name in $names) { $columns[$name]=$x; PutValue $x $y $name Write; $x++ }
                            $y++
                        }
                        if (!$columns.Count -or @($names | Where-Object { !$columns.Contains($_) }).Count) { throw 'Row properties must match the sheet headers.' }
                        foreach ($item in $items) {
                            foreach ($name in $columns.Keys) { PutValue $columns[$name] $y $item.$name Auto }
                            $y++
                        }
                    }
                    Clear {
                        foreach ($c in $cells.Values) {
                            $ref=$c.GetAttribute('r')
                            $cy=[int]($ref -replace '^[A-Z]+','')
                            if ($cy -lt $y -or $cy -gt $bottom) { continue }
                            $cx=Column $ref
                            if ($cx -ge $x -and $cx -le $right) { [void]$c.ParentNode.RemoveChild($c) }
                        }
                    }
                    Format {
                        if (($right-$x+1.0)*($bottom-$y+1) -gt 100000) { throw 'Format at most 100,000 cells per step.' }
                        $index=StyleIndex $Value
                        for ($j=$y;$j -le $bottom;$j++) {
                            for ($i=$x;$i -le $right;$i++) { (CellAt $i $j).SetAttribute('s',[string]$index) }
                        }
                    }
                    Filter {
                        $filter=InsertNode $root 'autoFilter' ($prior+@('cols','sheetData','sheetCalcPr','sheetProtection','protectedRanges','scenarios'))
                        $filter.RemoveAll()
                        $filter.SetAttribute('ref',$Address)
                    }
                    Freeze {
                        if ($Value -lt 0 -or $Value -ge 1048576) { throw 'Invalid number of rows.' }
                        $views=InsertNode $root 'sheetViews' @('sheetPr','dimension')
                        $view=InsertNode $views 'sheetView' @()
                        $view.SetAttribute('workbookViewId','0')
                        $pane=InsertNode $view 'pane' @()
                        $pane.RemoveAll()
                        if (!$Value) { [void]$view.RemoveChild($pane) }
                        else {
                            $pane.SetAttribute('state','frozen')
                            $pane.SetAttribute('ySplit',[string]$Value)
                            $pane.SetAttribute('topLeftCell',('A'+(1+$Value)))
                            $pane.SetAttribute('activePane','bottomLeft')
                        }
                    }
                    Width {
                        if ($Value -lt 1 -or $Value -gt 255) { throw 'Width must be between 1 and 255.' }
                        $cols=InsertNode $root 'cols' $prior
                        $col=$xml.CreateElement('col',$ns)
                        $next=$null
                        foreach ($span in @($cols.ChildNodes)) {
                            $min=[int]$span.GetAttribute('min'); $max=[int]$span.GetAttribute('max')
                            if ($min -gt $x) { $next=$span; break }
                            if ($max -lt $x) { continue }
                            $col=$span.CloneNode($true)
                            if ($min -lt $x) {
                                $left=$span.CloneNode($true)
                                $left.SetAttribute('max',[string]($x-1))
                                [void]$cols.InsertBefore($left,$span)
                            }
                            if ($max -gt $x) { $span.SetAttribute('min',[string]($x+1)); $next=$span }
                            else { $next=$span.NextSibling; [void]$cols.RemoveChild($span) }
                            break
                        }
                        $col.SetAttribute('min',[string]$x); $col.SetAttribute('max',[string]$x)
                        $col.SetAttribute('width',[string]$Value); $col.SetAttribute('customWidth','1')
                        [void]$cols.InsertBefore($col,$next)
                    }
                    default { throw "Unknown Excel operation '$Action'." }
                }
                $dimension=ChildNode $root 'dimension'
                if ($dimension) { [void]$root.RemoveChild($dimension) }
                SavePart $part $xml
                if ($Action -in 'Formula','Write','Number','Clear','Table','Append') {
                    $calc=InsertNode $book.DocumentElement 'calcPr' @('fileVersion','fileSharing','workbookPr','workbookProtection','bookViews','sheets','functionGroups','externalReferences','definedNames')
                    $calc.SetAttribute('fullCalcOnLoad','1')
                    SavePart 'xl/workbook.xml' $book
                }
            }
        } finally { $zip.Dispose() }
        $backup=$tmp+'.bak'
        [IO.File]::Replace($tmp,$file,$backup)
        [IO.File]::Delete($backup)
    } finally { if (!$readOnly -and [IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) } }
}
#endregion
