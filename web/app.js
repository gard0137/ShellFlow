import { initialize, library, actions, commands, step, statement, issues, variable } from './catalog.js'
import { scan, parse, compose, wrap, unwrap } from './powershell.js'
import { createEditor } from './editor.js'
import { icon, symbol, groupOrder } from './icons.js'
import { $, esc, button, match, choice, toast, menu, dialog, picker, editInputs, editStep } from './ui.js'

const data = SHELLFLOW_RESOURCES
initialize(data)
const examples = data.examples
const report = examples['File report'].replace(
  '$sorted = @($files',
  '$filtered = @($files | Where-Object { $_.Length -gt 0 })\n$sorted = @($filtered',
)
const templates = [
  ['Untitled', 'Start with an empty workflow', 'Script', ''],
  ['File report', 'Find non-empty files, sort them and return a report', 'Files', report],
  ['Names', 'Split a list, trim the names and remove duplicates', 'Map', examples.Names],
  ['Branches', 'Use a loop with a nested if / else', 'Else', examples.Branches],
  ['Pipeline', 'Accept pipeline input and return objects', 'Input', examples.Pipeline],
  [
    'Web table',
    'Open a page and extract a table using a CSS selector',
    'WebTable',
    compose({
      inputs: [{ name: 'Url', type: 'string', value: '', required: true }],
      steps: [
        step('WebStart', ['browser', '$Url']),
        step('WebWait', ['browser', 'table']),
        step('WebTable'),
        step('Out', ['$rows']),
        step('WebClose'),
      ],
    }),
  ],
]

for (const el of document.querySelectorAll('[data-icon]')) {
  el.innerHTML = icon(el.dataset.icon)
  if (el.title) el.setAttribute('aria-label', el.title)
}
const storage = 'shellflow-web:v1'
function load(key, fallback) {
  try {
    return JSON.parse(localStorage.getItem(key)) ?? fallback
  } catch {
    return fallback
  }
}
function theme(dark) {
  document.documentElement.classList.toggle('dark', dark)
  $('#theme').innerHTML = icon(dark ? 'Sun' : 'Moon')
  $('#theme').title = dark ? 'Light mode' : 'Dark mode'
  $('#theme').setAttribute('aria-label', $('#theme').title)
  try {
    localStorage.setItem(storage + ':dark', JSON.stringify(dark))
  } catch {}
}
theme(load(storage + ':dark', false))
$('#theme').onclick = () => theme(!document.documentElement.classList.contains('dark'))

function page(name) {
  $('main').dataset.page = name
  for (const b of document.querySelectorAll('nav button'))
    b.classList.toggle('active', b.dataset.page === name)
}
for (const b of document.querySelectorAll('nav button')) b.onclick = () => page(b.dataset.page)

const file = (name, text) => ({ name, ...parse(text), text, draft: null })
let autosave = load(storage + ':enabled', true)
let doc = (autosave && load(storage, null)) || file('File report', report)
let undo = [],
  redo = [],
  variables = [],
  dragged,
  showVars = false
const source = () => doc.draft ?? doc.text
function save() {
  try {
    if (!autosave) {
      localStorage.removeItem(storage)
      $('#saved').textContent = 'Autosave off'
      return
    }
    localStorage.setItem(storage, JSON.stringify(doc))
    $('#saved').innerHTML = icon('CheckCheck') + 'Saved locally'
  } catch {
    $('#saved').textContent = 'Storage unavailable'
    $('#saved').title = 'Export your script to keep a copy.'
  }
}
const editor = createEditor((text) => {
  doc.draft = text === doc.text ? null : text
  refreshCode()
  save()
})

function ready() {
  if (doc.draft === null) return true
  page('right')
  toast('Apply or discard the PowerShell edits first.')
  return false
}
function change(fn, rebuild = true) {
  undo.push(structuredClone(doc))
  if (undo.length > 60) undo.shift()
  redo = []
  fn()
  if (rebuild) doc.text = compose(doc)
  render()
}
function history(from, to) {
  if (!from.length || !ready()) return
  to.push(doc)
  doc = from.pop()
  render()
}
$('#undo').onclick = () => history(undo, redo)
$('#redo').onclick = () => history(redo, undo)
$('#apply').onclick = () => {
  const error = scan(source()).errors[0]
  if (error) return toast(error)
  const next = file(doc.name, source())
  doc.draft = null
  change(() => (doc = next), false)
  page('workflow')
  toast('Workflow updated from PowerShell')
}
$('#revert').onclick = () => {
  doc.draft = null
  render()
}

function visit(steps, fn) {
  for (const item of steps) {
    fn(item)
    for (const value of item.values) if (Array.isArray(value)) visit(value, fn)
  }
}
function refreshCode() {
  const dirty = doc.draft !== null
  $('#apply').hidden = $('#revert').hidden = !dirty
  $('#format').hidden = dirty
  $('#apply').title = 'Update workflow from editor (Ctrl+Enter)'
  $('#undo').disabled = dirty || !undo.length
  $('#redo').disabled = dirty || !redo.length
  const { mask, errors } = scan(source())
  const vars = new Map()
  for (const [v] of mask.matchAll(/\$[a-z_]\w*/gi)) {
    const key = v.toLowerCase()
    if (!['$true', '$false', '$null', '$_'].includes(key)) vars.set(key, v)
  }
  variables = [...vars.values()]
  $('#varCount').textContent = variables.length
  $('#checks').classList.toggle('active', !showVars)
  $('#vars').classList.toggle('active', showVars)
  const details = $('#details')
  if (showVars) {
    details.innerHTML =
      variables
        .map(
          (v) =>
            '<div><code>' +
            esc(v) +
            '</code><small>' +
            (doc.inputs.some((p) => variable(p.name).toLowerCase() === v.slice(1).toLowerCase())
              ? 'Input'
              : 'Script') +
            '</small></div>',
        )
        .join('') || 'No variables in this script.'
    return
  }
  const problems = [...errors]
  const names = doc.inputs.map((p) => variable(p.name).toLowerCase())
  if (!dirty && new Set(names).size !== names.length) problems.push('Script input names must be unique.')
  let count = 0,
    raw = 0
  if (!dirty)
    visit(doc.steps, (item) => {
      count++
      if (item.kind === 'Script') raw++
      for (const problem of issues(item)) problems.push(library.get(item.kind).label + ' · ' + problem)
    })
  const row = (glyph, text, cls = '') => '<div class="' + cls + '">' + icon(glyph) + esc(text) + '</div>'
  if (problems.length) details.innerHTML = problems.map((s) => row('CircleAlert', s, 'warning')).join('')
  else if (dirty)
    details.innerHTML =
      row('CodeXml', 'Unapplied PowerShell edits') + 'Apply to rebuild the workflow and check action fields.'
  else if (!doc.steps.length) details.textContent = 'Add an action to check your workflow.'
  else {
    details.innerHTML =
      row('CircleCheck', 'All workflow checks passed', 'pass') +
      row('Check', count + ' ' + (count === 1 ? 'step' : 'steps') + ' checked for required fields') +
      row('Check', 'Balanced quotes and brackets') +
      (raw
        ? row(
            'FileCode',
            raw + ' custom code ' + (raw === 1 ? 'block' : 'blocks') + ' · Review in PowerShell',
          )
        : row('Check', 'Ready to export as a .ps1 file'))
  }
}
$('#vars').onclick = () => {
  showVars = true
  refreshCode()
}
$('#checks').onclick = () => {
  showVars = false
  refreshCode()
}

// Address alternating step and branch indices, so moves never require copying a parent.
const pathOf = (s) => (s === '' ? [] : s.split('.').map(Number))
function list(path) {
  let items = doc.steps
  for (let i = 0; i < path.length; i += 2) items = items[path[i]].values[path[i + 1]]
  return items
}
function locate(path) {
  const parent = list(path.slice(0, -1)),
    index = path.at(-1)
  return { parent, index, item: parent[index] }
}

function summary(item) {
  const { kind, values } = item,
    spec = library.get(kind)
  const chip = (s) => esc(s).replace(/\$[a-z_]\w*/gi, (v) => '<code>' + v + '</code>')
  const text = statement(item).split('\n')[0]
  if (kind === 'Script' || spec.sets) return chip(text)
  if (kind === 'For') return chip('$' + variable(values[0]) + ' in ' + values[1])
  if (kind === 'Repeat') return chip(values[1] + ' repetitions')
  if (kind === 'Try') return 'Handle errors in a catch block'
  const args = values.filter((v, i) => v && !Array.isArray(v) && !'vk'.includes(spec.fields[i].type))
  const target = text.match(/^(\$\w+) = /)?.[1]
  if (!args.length && !target) return chip(text)
  if (kind === 'Columns' && args[1]) args[1] = args[1].replaceAll("'", '')
  return (
    args.map(chip).join(' &nbsp;·&nbsp; ') +
    (target ? (args.length ? icon('ArrowRight') : '') + chip(target) : '')
  )
}
function sequence(steps, path = []) {
  const slot = (i, last = false) => {
    const addr = [...path, i].join('.')
    return last
      ? '<button class="add" data-slot="' + addr + '">' + icon('Plus') + 'Add action</button>'
      : '<div class="slot" data-slot="' + addr + '">' + button('Plus', 'Insert action') + '</div>'
  }
  let html = ''
  steps.forEach((item, i) => {
    const spec = library.get(item.kind),
      addr = [...path, i]
    const branches = item.values
      .map((v, j) =>
        Array.isArray(v)
          ? '<div class="branch"><div><label>' +
            esc(spec.fields[j].label) +
            '</label>' +
            sequence(v, [...addr, j]) +
            '</div></div>'
          : '',
      )
      .join('')
    html +=
      slot(i) +
      '<article class="step ' +
      (issues(item).length ? 'invalid' : '') +
      '" data-path="' +
      addr.join('.') +
      '">' +
      '<div class="stepHead" draggable="true"><span class="grip">' +
      icon('GripVertical') +
      '</span>' +
      symbol(spec, true) +
      '<button class="edit" title="Edit ' +
      esc(spec.label) +
      '"><span>' +
      esc(spec.label) +
      '</span><span class="summary">' +
      summary(item) +
      '</span></button>' +
      button('Ellipsis', 'Options for ' + spec.label, 'class="more"') +
      '</div>' +
      branches +
      '</article>'
  })
  return html + (steps.length ? slot(steps.length) : '') + slot(steps.length, true)
}
function render() {
  $('#name').textContent = doc.name + '.ps1'
  document.title = doc.name + '.ps1 · ShellFlow Web'
  $('#inputCount').textContent = doc.inputs.length
  let count = 0
  visit(doc.steps, () => count++)
  $('#count').textContent = count + (count === 1 ? ' step' : ' steps')
  $('#canvas').innerHTML =
    (!count
      ? '<div class="empty">' +
        icon('Workflow') +
        '<h2>Build your workflow</h2>Drag an activity here or choose one from the library.</div>'
      : '') +
    '<div class="sequence">' +
    sequence(doc.steps) +
    '</div>'
  editor.show(source())
  refreshCode()
  save()
}
function reveal(path) {
  page('workflow')
  const card = $('[data-path="' + path.join('.') + '"]')
  card?.scrollIntoView({ block: 'nearest' })
  card?.animate([{ outline: '2px solid var(--accent)' }, { outline: '2px solid transparent' }], 650)
}
function insert(kind, path = [doc.steps.length]) {
  if (!ready()) return
  const item = step(kind)
  const add = (item) => {
    change(() => locate(path).parent.splice(path.at(-1), 0, item))
    reveal(path)
  }
  if (issues(item).length || library.get(kind).sets || kind === 'Script' || item.values.includes(''))
    editStep(item, variables, add)
  else add(item)
}
function move(from, to) {
  if (from.every((v, i) => v === to[i]) && to.length > from.length)
    return toast('An action cannot contain itself.')
  const a = locate(from),
    b = locate(to)
  const index = b.index - (a.parent === b.parent && a.index < b.index ? 1 : 0)
  if (a.parent === b.parent && index === a.index) return
  change(() => {
    a.parent.splice(a.index, 1)
    b.parent.splice(index, 0, a.item)
  })
}
$('#canvas').onclick = (e) => {
  const slot = e.target.closest('[data-slot]')
  const head = e.target.closest('.stepHead')
  if ((!slot && !head) || !ready()) return
  if (slot) return picker((kind) => insert(kind, pathOf(slot.dataset.slot)))
  const path = pathOf(head.parentElement.dataset.path)
  const { parent, index, item } = locate(path)
  const edit = () =>
    editStep(structuredClone(item), variables, (next) => change(() => (parent[index] = next)))
  if (!e.target.closest('.more')) return edit()
  const adjacent = (delta) => [...path.slice(0, -1), index + delta]
  menu(e.target.closest('button'), [
    ['Pencil', 'Edit action', edit],
    ['CopyPlus', 'Duplicate', () => change(() => parent.splice(index + 1, 0, structuredClone(item)))],
    ['ArrowUp', 'Move up', () => move(path, adjacent(-1)), index === 0],
    ['ArrowDown', 'Move down', () => move(path, adjacent(2)), index === parent.length - 1],
    ['Trash2', 'Delete', () => change(() => parent.splice(index, 1))],
  ])
}

document.addEventListener('dragstart', (e) => {
  const el = e.target.closest('[draggable=true]')
  if (!el) return
  if (!ready()) {
    e.preventDefault()
    return
  }
  dragged = el.dataset.kind ? { kind: el.dataset.kind } : { path: pathOf(el.parentElement.dataset.path) }
  e.dataTransfer.setData('text/plain', el.textContent)
  e.dataTransfer.effectAllowed = dragged.kind ? 'copy' : 'move'
  document.body.classList.add('dragging')
})
function stopDrag() {
  dragged = null
  $('.over')?.classList.remove('over')
  document.body.classList.remove('dragging')
}
document.addEventListener('dragend', stopDrag)
function dropSite(e) {
  const slot = e.target.closest('[data-slot]')
  if (slot) return slot
  const branch = e.target.closest('.branch')
  if (branch && !e.target.closest('.stepHead')) return branch.querySelector(':scope > div > .add')
  const card = e.target.closest('.step')
  if (!card) return $('.sequence>.add')
  const bounds = card.getBoundingClientRect()
  return e.clientY < bounds.top + bounds.height / 2 ? card.previousElementSibling : card.nextElementSibling
}
$('#canvas').ondragover = (e) => {
  if (!dragged) return
  e.preventDefault()
  e.dataTransfer.dropEffect = dragged.kind ? 'copy' : 'move'
  $('.over')?.classList.remove('over')
  dropSite(e)?.classList.add('over')
}
$('#canvas').ondrop = (e) => {
  if (!dragged) return
  e.preventDefault()
  const target = pathOf(dropSite(e).dataset.slot),
    { kind, path } = dragged
  stopDrag()
  if (kind) insert(kind, target)
  else move(path, target)
}

let cmd = false
const expanded = new Set(['Inputs & output', 'Management'])
const groups = $('#groups'),
  query = $('#query')
function libraryView() {
  const catalog = cmd ? commands : actions
  $('#catalogTabs').innerHTML = ['Activities', 'Cmdlets']
    .map(
      (t, i) =>
        '<button class="' +
        (Number(cmd) === i ? 'active' : '') +
        '">' +
        t +
        '<span>' +
        (i ? commands : actions).length +
        '</span></button>',
    )
    .join('')
  query.placeholder = cmd ? 'Search cmdlets' : 'Search activities'
  const names = cmd ? [...new Set(commands.map((c) => c.group))].sort() : groupOrder
  groups.innerHTML =
    names
      .map((name) => {
        const list = catalog.filter((spec) => spec.group === name && match(spec, query.value))
        if (!list.length) return ''
        const open = expanded.has(name) || !!query.value
        return (
          '<div class="group"><button class="heading" aria-expanded="' +
          open +
          '" data-name="' +
          esc(name) +
          '">' +
          symbol({ group: name }) +
          '<span>' +
          esc(name) +
          '</span><small>' +
          list.length +
          '</small>' +
          icon(open ? 'ChevronDown' : 'ChevronRight') +
          '</button>' +
          (open ? list.map((a) => choice(a)).join('') : '') +
          '</div>'
        )
      })
      .join('') || '<div class="empty">No matches in ' + (cmd ? 'cmdlets' : 'activities') + '.</div>'
}
$('#catalogTabs').onclick = (e) => {
  const b = e.target.closest('button')
  if (!b) return
  cmd = b !== $('#catalogTabs button')
  query.value = ''
  libraryView()
  groups.scrollTop = 0
}
groups.onclick = (e) => {
  const b = e.target.closest('button')
  if (!b) return
  if (b.dataset.kind) return insert(b.dataset.kind)
  const name = b.dataset.name
  if (query.value) {
    query.value = ''
    expanded.add(name)
  } else if (expanded.has(name)) expanded.delete(name)
  else expanded.add(name)
  libraryView()
}
query.oninput = () => {
  libraryView()
  groups.scrollTop = 0
}
$('#inputs').onclick = () => {
  if (!ready()) return
  if (!doc.inputs.length && /^\s*param\s*\(/im.test(doc.text))
    return toast('Edit the existing parameter block in PowerShell.')
  editInputs(structuredClone(doc.inputs), (next) => change(() => (doc.inputs = next)))
}

function replace(name, text) {
  change(() => (doc = file(name, text)), false)
  $('#canvas').scrollTop = 0
  page('workflow')
  toast('Opened ' + name + '.ps1 · Undo to restore the previous workflow')
}
$('#desktop').onclick = () => {
  dialog(
    'ShellFlow Desktop',
    `<div class="editions">
      <p><strong>ShellFlow Web</strong> lets you build and edit scripts in your browser. Export a .ps1 file to take your work with you.</p>
      <p><strong>ShellFlow Desktop</strong> adds the Windows recorder, live element selection, installed PowerShell modules and local script execution. Open your exported file in the desktop app to continue.</p>
      <a class="download" href="https://github.com/sudoKG/ShellFlow/releases/latest/download/ShellFlow-win-x64.zip" target="_blank" rel="noopener noreferrer">${icon('Download')} Download for Windows x64</a>
      <p>Extract the ZIP and open ShellFlow.exe. The current release is unsigned.</p>
      <a href="https://github.com/sudoKG/ShellFlow/releases/latest" target="_blank" rel="noopener noreferrer">Release notes</a>
      · <a href="https://github.com/sudoKG/ShellFlow/tree/main/web" target="_blank" rel="noopener noreferrer">Web guide</a>
      · <a href="https://github.com/sudoKG/ShellFlow/blob/main/PRIVACY.md" target="_blank" rel="noopener noreferrer">Privacy</a>
    </div>`,
  )
}
$('#templates').onclick = () => {
  if (!ready()) return
  dialog(
    'Workflow templates',
    '<p>Choose a starting point. Undo restores the current workflow.</p>' +
      templates
        .map(
          ([name, desc, kind], i) =>
            '<button type="button" class="template" data-template="' +
            i +
            '">' +
            symbol(library.get(kind), true) +
            '<span>' +
            name +
            '<small>' +
            desc +
            '</small></span></button>',
        )
        .join(''),
  )
  for (const b of document.querySelectorAll('.template'))
    b.onclick = () => {
      const [name, , , text] = templates[b.dataset.template]
      $('#modal').close()
      replace(name, text)
    }
}
$('#file').onclick = () =>
  menu($('#file'), [
    [
      'Pencil',
      'Rename',
      () => {
        dialog(
          'Rename script',
          '<label class="field">File name<input id="filename" value="' + esc(doc.name) + '"></label>',
          'Rename',
          () => {
            const name = $('#filename')
              .value.trim()
              .replace(/\.ps1$/i, '')
            if (!name || /[\\/:*?"<>|]/.test(name)) return 'Enter a valid file name.'
            change(() => (doc.name = name), false)
          },
        )
        $('#filename').select()
      },
    ],
    [
      'FilePlus2',
      'New workflow',
      () => {
        if (ready()) replace('Untitled', '')
      },
    ],
    ['LayoutTemplate', 'Templates', () => $('#templates').click()],
    [
      'HardDrive',
      autosave ? 'Turn off autosave' : 'Turn on autosave',
      () => {
        autosave = !autosave
        try {
          localStorage.setItem(storage + ':enabled', JSON.stringify(autosave))
        } catch {}
        save()
        toast(autosave ? 'Local autosave enabled.' : 'Local draft removed. Export before closing this tab.')
      },
    ],
  ])
$('#open').onclick = () => {
  if (ready()) $('#upload').click()
}
$('#upload').onchange = async (e) => {
  const f = e.target.files[0]
  if (!f) return
  e.target.value = ''
  try {
    if (f.size > 2 * 1024 * 1024) throw Error('Open a script smaller than 2 MB.')
    const bytes = new Uint8Array(await f.arrayBuffer())
    const encoding =
      bytes[0] === 255 && bytes[1] === 254
        ? 'utf-16le'
        : bytes[0] === 254 && bytes[1] === 255
          ? 'utf-16be'
          : 'utf-8'
    const text = new TextDecoder(encoding, { fatal: true }).decode(bytes)
    if (text.includes('\0')) throw Error('Choose a text script.')
    replace(f.name.replace(/\.(txt|ps1)$/i, ''), unwrap(text))
  } catch (error) {
    toast('Unable to open file. ' + error.message)
  }
}
$('#export').onclick = () => {
  let body
  try {
    body = wrap(source()).replace(/\n/g, '\r\n')
  } catch (error) {
    return toast(error.message)
  }
  const url = URL.createObjectURL(new Blob(['\uFEFF', body], { type: 'text/plain;charset=utf-8' }))
  const a = document.createElement('a')
  a.href = url
  a.download = doc.name + '.ps1'
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 10000)
  toast('Exported ' + a.download)
}
$('#copy').onclick = async () => {
  let body
  try {
    body = wrap(source())
  } catch (error) {
    return toast(error.message)
  }
  try {
    await navigator.clipboard.writeText(body)
    toast('PowerShell copied')
  } catch {
    dialog('Copy PowerShell', '<textarea readonly>' + esc(body) + '</textarea>')
    $('#fields textarea').select()
  }
}
$('#expand').onclick = () => {
  const expanded = document.body.classList.toggle('expanded')
  $('#expand').innerHTML = icon(expanded ? 'Minimize2' : 'Maximize2')
  $('#expand').title = expanded ? 'Restore layout' : 'Expand editor'
  $('#expand').setAttribute('aria-label', $('#expand').title)
  if (expanded) editor.focus()
}
document.addEventListener('keydown', (e) => {
  if ($('#modal').open) return
  if (e.key === 'Escape' && document.body.classList.contains('expanded')) $('#expand').click()
  if (!e.ctrlKey && !e.metaKey) return
  const key = e.key.toLowerCase()
  if (key === 's') $('#export').click()
  else if (key === 'k') {
    if (document.body.classList.contains('expanded')) $('#expand').click()
    page('library')
    query.focus()
    query.select()
  } else if (key === 'enter' && doc.draft !== null) $('#apply').click()
  else if (e.target.closest('input,textarea,.cm-editor')) return
  else if (key === 'z') $(e.shiftKey ? '#redo' : '#undo').click()
  else if (key === 'y') $('#redo').click()
  else return
  e.preventDefault()
})
libraryView()
render()
