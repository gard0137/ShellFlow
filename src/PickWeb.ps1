$ErrorActionPreference = 'Stop'
$browser = Start-FlowBrowser -Url $env:FLOWSHELL_PICK_URL -Engine $env:FLOWSHELL_PICK_ENGINE -Mode Visible
try {
    $js = @'
(tableOnly) => new Promise(resolve => {
  const banner = document.createElement('div');
  banner.style.cssText = 'pointer-events:none;position:fixed;bottom:16px;left:16px;background:#26395a;color:white;padding:12px 20px;font:15px system-ui;z-index:2147483647;border-radius:8px';
  banner.textContent = 'FlowShell  /  Shift + click a ' + (tableOnly?'table':'target') + ' to select    ·    Esc to cancel';
  document.body.appendChild(banner);
  let last, original;
  function target(e) { return tableOnly ? e.target.closest('table') : e.target; }
  document.addEventListener('mouseover', e => {
    if (last) last.style.outline = original;
    last = target(e);
    if (last) { original = last.style.outline; last.style.outline = '3px solid #8555ff'; }
  },true);
  document.addEventListener('keydown', e => { if (e.key === 'Escape') resolve(''); },true);
  document.addEventListener('click',e=>{
    if (!e.shiftKey) return;
    e.preventDefault(); e.stopImmediatePropagation();
    let node = target(e);
    if (!node) return;
    const path=[];
    while (node) {
      if (node.id && document.querySelectorAll('#'+CSS.escape(node.id)).length===1) {
        path.unshift('#'+CSS.escape(node.id)); break;
      }
      let i=1, prev=node;
      while ((prev=prev.previousElementSibling)) if (prev.localName===node.localName) i++;
      path.unshift(CSS.escape(node.localName)+':nth-of-type('+i+')');
      node=node.parentElement;
    }
    resolve(path.join(' > '));
  },true);
})
'@
    $table = if ($env:FLOWSHELL_PICK_TABLE -eq '1') { 'true' } else { 'false' }
    $reply = Send-FlowProtocol $browser Runtime.evaluate @{expression="($js)($table)";awaitPromise=$true;returnByValue=$true} 120
    [IO.File]::WriteAllText($env:FLOWSHELL_PICK_RESULT,[string]$reply.result.value)
} finally { Stop-FlowBrowser $browser }
