#region ShellFlow browser
$script:FlowSessions = [Collections.ArrayList]::new()

function Send-FlowProtocol {
    param($Browser, $Method, [hashtable]$Data = @{}, [int]$Seconds = 20)
    $Browser.Sequence++
    $packet = @{ id=$Browser.Sequence; method=$Method; params=$Data } | ConvertTo-Json -Depth 12 -Compress
    $token = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds($Seconds))
    $stream = [IO.MemoryStream]::new()
    try {
        $socket = $Browser.Socket
        $bytes = [Text.Encoding]::UTF8.GetBytes($packet)
        [void]$socket.SendAsync([ArraySegment[byte]]::new($bytes),'Text',$true,$token.Token).GetAwaiter().GetResult()
        $buffer = [ArraySegment[byte]]::new([byte[]]::new(65536))
        do {
            $stream.SetLength(0)
            do {
                $chunk = $socket.ReceiveAsync($buffer,$token.Token).GetAwaiter().GetResult()
                if ($chunk.MessageType -eq 'Close') { throw 'Browser disconnected.' }
                if ($stream.Length + $chunk.Count -gt 16MB) { throw 'Browser response exceeds 16 MB.' }
                $stream.Write($buffer.Array,0,$chunk.Count)
            } until ($chunk.EndOfMessage)
            $reply = ConvertFrom-Json -InputObject ([Text.Encoding]::UTF8.GetString($stream.ToArray()))
        } until ($reply.id -eq $Browser.Sequence)
        if ($reply.error) { throw $reply.error.message }
        if ($reply.result.exceptionDetails) { throw $reply.result.exceptionDetails.exception.description }
        return $reply.result
    } finally { $stream.Dispose(); $token.Dispose() }
}

function Connect-FlowTab {
    param($Browser, [string]$Id, [int]$Index = 1)
    $web = [Net.WebClient]::new()
    $web.Proxy = $null
    try {
        for ($attempt=0; $attempt -lt 60; $attempt++) {
            $list = ConvertFrom-Json -InputObject $web.DownloadString("http://127.0.0.1:$($Browser.Port)/json/list")
            $pages = @($list | Where-Object { $_.type -eq 'page' -and $_.url -match '^(https?:|file:|about:blank)' })
            if ($Id) { $page = $pages | Where-Object id -eq $Id | Select-Object -First 1 }
            elseif ($Index -ge 1) { $page = $pages[$Index-1] }
            if ($page) { break }
            Start-Sleep -Milliseconds 100
        }
        if (!$page) { throw "No such browser tab. Found $($pages.Count) pages." }
        $socket = [Net.WebSockets.ClientWebSocket]::new()
        $socket.Options.Proxy = $null
        $token = [Threading.CancellationTokenSource]::new(10000)
        try {
            $url = "ws://127.0.0.1:$($Browser.Port)/devtools/page/$($page.id)"
            [void]$socket.ConnectAsync([uri]$url,$token.Token).GetAwaiter().GetResult()
        } finally { $token.Dispose() }
        if ($Browser.Socket) { $Browser.Socket.Dispose() }
        $Browser.Socket = $socket
        $null = Send-FlowProtocol $Browser Page.bringToFront
    } finally { $web.Dispose() }
}

function Stop-FlowBrowser {
    param($Browser)
    if (!$Browser -or !$script:FlowSessions.Contains($Browser)) { return }
    $script:FlowSessions.Remove($Browser)
    if ($Browser.Socket) {
        try { $null = Send-FlowProtocol $Browser Browser.close @{} 3 } catch {}
        $Browser.Socket.Dispose()
    }
    if ($Browser.Process) {
        if (!$Browser.Process.WaitForExit(4000)) { $Browser.Process.Kill(); [void]$Browser.Process.WaitForExit(3000) }
        $Browser.Process.Dispose()
    }
    $root = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $dir = [IO.Path]::GetFullPath($Browser.Profile)
    if ([IO.Path]::GetDirectoryName($dir) -eq $root -and [IO.Path]::GetFileName($dir) -match '^ShellFlow-web-[a-f0-9]{32}$') {
        for ($i=0;$i -lt 10;$i++) {
            try { if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir,$true) }; return }
            catch { Start-Sleep -Milliseconds 150 }
        }
        Write-Warning "Could not remove temporary profile $dir."
    }
}

function Start-FlowBrowser {
    param([string]$Url, [ValidateSet('Chrome','Edge')]$Engine = 'Chrome', [ValidateSet('Visible','Headless')]$Mode = 'Visible')
    $ErrorActionPreference = 'Stop'
    $app = if ($Engine -eq 'Edge') { 'Microsoft\Edge\Application\msedge.exe' } else { 'Google\Chrome\Application\chrome.exe' }
    $exe = @($env:ProgramFiles,[Environment]::GetFolderPath('ProgramFilesX86'),$env:LOCALAPPDATA) |
        ForEach-Object { Join-Path $_ $app } | Where-Object { [IO.File]::Exists($_) } | Select-Object -First 1
    if (!$exe) { throw "$Engine was not found. Choose Chrome or Edge in Open browser." }
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('ShellFlow-web-'+[guid]::NewGuid().ToString('N'))
    $session = [pscustomobject]@{ Profile=$dir; Process=$null; Socket=$null; Port=0; Sequence=0 }
    [void]$script:FlowSessions.Add($session)
    try {
        $flags = '--user-data-dir="'+$dir+'" --remote-debugging-port=0 --remote-debugging-address=127.0.0.1 --no-first-run --no-default-browser-check --disable-sync'
        $style = 'Normal'
        if ($Mode -eq 'Headless') { $flags += ' --headless=new'; $style = 'Hidden' }
        $session.Process = Start-Process -FilePath $exe -ArgumentList ($flags+' about:blank') -WindowStyle $style -PassThru
        $portFile = Join-Path $dir 'DevToolsActivePort'
        for ($i=0;$i -lt 200;$i++) {
            if ([IO.File]::Exists($portFile)) {
                $session.Port = [int]([IO.File]::ReadAllLines($portFile)[0])
                if ($session.Port) { break }
            }
            Start-Sleep -Milliseconds 100
        }
        if (!$session.Port) { throw "$Engine did not start its automation service." }
        Connect-FlowTab $session
        GoTo-FlowBrowser $session $Url
        return $session
    } catch { Stop-FlowBrowser $session; throw }
}

function GoTo-FlowBrowser {
    param($Browser,[string]$Url,[switch]$NewTab)
    $ErrorActionPreference = 'Stop'
    if (!$Url) { throw 'Enter a URL or local HTML path.' }
    if ($Url -notmatch '^(https?://|file:)' ) {
        if (![IO.Path]::IsPathRooted($Url)) { $Url = Join-Path $PSScriptRoot $Url }
        if ($Url -notmatch '\.html?$') { throw 'Use an HTTP(S) URL or a local HTML file.' }
        $Url = ([uri](Get-Item -LiteralPath $Url).FullName).AbsoluteUri
    }
    if ($NewTab) {
        $target = Send-FlowProtocol $Browser Target.createTarget @{url='about:blank'}
        Connect-FlowTab $Browser $target.targetId
    }
    $result = Send-FlowProtocol $Browser Page.navigate @{url=$Url}
    if ($result.errorText) { throw "Navigation failed. $($result.errorText)" }
    for ($i=0;$i -lt 300;$i++) {
        $ready = Send-FlowProtocol $Browser Runtime.evaluate @{expression='document.readyState'}
        if ($ready.result.value -in 'interactive','complete') { return }
        Start-Sleep -Milliseconds 100
    }
    throw 'Page did not load in 30 seconds.'
}

function Save-FlowBrowser {
    param($Browser,[string]$Selector,[string]$Path,[int]$Timeout=60)
    $ErrorActionPreference = 'Stop'
    $file = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    if ([IO.File]::Exists($file)) { throw 'Choose a new download file name.' }
    $folder = Join-Path $Browser.Profile ([guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($folder)
    $null = Send-FlowProtocol $Browser Browser.setDownloadBehavior @{behavior='allow';downloadPath=$folder}
    try {
        Invoke-FlowBrowser -Browser $Browser -Action Click -Selector $Selector
        $timer=[Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 200
            $files = @([IO.Directory]::GetFiles($folder))
            if ($files.Count -eq 1 -and $files[0] -notmatch '\.(crdownload|tmp)$') {
                [IO.File]::Copy($files[0],$file,$false)
                return
            }
        } while ($timer.Elapsed.TotalSeconds -lt $Timeout)
        throw 'Timed out waiting for one completed browser download.'
    } finally {
        $null = Send-FlowProtocol $Browser Browser.setDownloadBehavior @{behavior='default'}
    }
}

function Invoke-FlowBrowser {
    param($Browser,[string]$Action,[string]$Selector,[string]$Value,[int]$Timeout=15)
    $ErrorActionPreference = 'Stop'
    $js = @'
({action, selector, value}) => {
  if (action === 'Title') return document.title;
  if (action === 'Url') return location.href;
  const all = Array.from(document.querySelectorAll(selector));
  if (action === 'Exists') return all.length > 0;
  if (!all.length) return undefined;
  if (action === 'Texts') return all.map(e => e.innerText ?? e.textContent);
  if (action === 'Links') return all.filter(e => e.matches('a[href]')).map(e => ({Text:e.innerText, Url:e.href}));
  if (all.length !== 1) throw Error('Expected one match, found ' + all.length);
  const e = all[0];
  if (e.matches('input[type=password],input[type=file]')) throw Error('Protected field');
  switch (action) {
    case 'Wait': return true;
    case 'Text': return e.innerText ?? e.textContent;
    case 'Value': return e.value ?? null;
    case 'Attribute': return e.getAttribute(value);
    case 'Click': e.scrollIntoView({block:'center'}); e.click(); return true;
    case 'Check': case 'Uncheck':
      if (!e.matches('input[type=checkbox]')) throw Error('Expected a checkbox');
      if (e.checked !== (action === 'Check')) e.click();
      return true;
    case 'Fill': case 'Select': {
      if (action === 'Select') {
        const option = Array.from(e.options || []).find(o=>o.value === value || o.text === value);
        if (!option) throw Error('Option not found');
        value = option.value;
      }
      if (e.isContentEditable) e.textContent = value;
      else {
        const prop = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(e),'value');
        if (!prop?.set || e.disabled || e.readOnly) throw Error('Field is not editable');
        prop.set.call(e,value);
      }
      for (const name of ['input','change']) e.dispatchEvent(new Event(name,{bubbles:true}));
      return true;
    }
    case 'Table': {
      if (!e.matches('table')) throw Error('Select a table');
      const [head,...rows] = Array.from(e.rows);
      if (!head) return [];
      const seen = new Set();
      const names = Array.from(head.cells,(c,i)=>{
        let name = c.innerText.trim() || 'Column'+(i+1);
        while (seen.has(name.toLowerCase())) name += '_';
        seen.add(name.toLowerCase());
        return name;
      });
      return rows.map(row => Object.fromEntries(names.map((n,i)=>[n,row.cells[i]?.innerText ?? ''])));
    }
    default: throw Error('Unknown browser action');
  }
}
'@
    $data = ConvertTo-Json -Compress -InputObject @{action=$Action;selector=$Selector;value=$Value}
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $answer = Send-FlowProtocol $Browser Runtime.evaluate @{expression="($js)($data)";returnByValue=$true}
        if ($answer.result.type -ne 'undefined') {
            if ($Action -notin 'Wait','Click','Check','Uncheck','Fill','Select') { return $answer.result.value }
            return
        }
        Start-Sleep -Milliseconds 150
    } while ($timer.Elapsed.TotalSeconds -lt $Timeout)
    throw "No match for '$Selector' within $Timeout seconds."
}
#endregion
