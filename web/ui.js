import { icon, symbol } from './icons.js'
import { actions, commands, library, step, statement, issues, block, variable } from './catalog.js'
import { types, scan, paramBlock } from './powershell.js'

export const $ = (selector) => document.querySelector(selector)
export const esc = (value) =>
  String(value)
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;')
export const button = (name, title, attrs = '') =>
  '<button type="button" title="' +
  esc(title) +
  '" aria-label="' +
  esc(title) +
  '" ' +
  attrs +
  '>' +
  icon(name) +
  '</button>'
export const match = (spec, q) =>
  q
    .toLowerCase()
    .trim()
    .split(/\s+/)
    .every((s) => spec.search.includes(s))
export function choice(spec, inDialog = false) {
  return (
    '<button type="button" class="choice" data-kind="' +
    spec.kind +
    '" draggable="' +
    !inDialog +
    '" title="' +
    esc(spec.label) +
    '">' +
    symbol(spec) +
    '<span>' +
    esc(spec.label) +
    '</span>' +
    (inDialog ? '<small>' + esc(spec.group) + '</small>' : icon('GripVertical')) +
    '</button>'
  )
}

let timer
export function toast(message) {
  $('#toast').hidden = false
  $('#toast').textContent = message
  clearTimeout(timer)
  timer = setTimeout(() => ($('#toast').hidden = true), 3400)
}

export function menu(anchor, items) {
  const box = $('#menu')
  box.innerHTML = items
    .map(
      ([glyph, label, , disabled], i) =>
        '<button data-item="' +
        i +
        '" ' +
        (disabled ? 'disabled' : '') +
        (glyph === 'Trash2' ? ' class="danger"' : '') +
        '>' +
        icon(glyph) +
        esc(label) +
        '</button>',
    )
    .join('')
  box.hidden = false
  const r = anchor.getBoundingClientRect()
  box.style.left = Math.max(6, Math.min(r.left, innerWidth - box.offsetWidth - 8)) + 'px'
  box.style.top =
    (r.bottom + box.offsetHeight + 8 > innerHeight
      ? Math.max(6, r.top - box.offsetHeight - 4)
      : r.bottom + 5) + 'px'
  box.onclick = (e) => {
    const b = e.target.closest('button')
    if (b) {
      box.hidden = true
      items[b.dataset.item][2]()
    }
  }
  box.querySelector('button:not(:disabled)')?.focus()
}
document.addEventListener('pointerdown', (e) => {
  if (!e.target.closest('#menu')) $('#menu').hidden = true
})
document.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') $('#menu').hidden = true
})
$('#cancel').onclick = $('#close').onclick = () => $('#modal').close()

export function dialog(title, html, action, save) {
  $('#dialogTitle').textContent = title
  $('#error').textContent = ''
  $('#fields').innerHTML = html
  $('#fields').scrollTop = 0
  $('footer').hidden = !action
  $('#submit').textContent = action || ''
  $('#form').onsubmit = (e) => {
    e.preventDefault()
    if (!save) return
    const error = save()
    if (error) $('#error').textContent = error
    else $('#modal').close()
  }
  if (!$('#modal').open) $('#modal').showModal()
  $('#fields input:not([type=checkbox]),#fields textarea')?.focus()
}
export function picker(insert) {
  dialog(
    'Add action',
    '<label class="search">' +
      icon('Search') +
      '<input type="search" placeholder="Search activities and cmdlets" aria-label="Find an action"></label><div id="results"></div>',
  )
  function results() {
    const q = $('#fields input').value
    $('#results').innerHTML =
      [...actions, ...commands]
        .filter((a) => match(a, q))
        .map((a) => choice(a, true))
        .join('') || '<p>No matching actions.</p>'
  }
  results()
  $('#fields input').oninput = results
  $('#results').onclick = (e) => {
    const b = e.target.closest('button')
    if (b) {
      $('#modal').close()
      insert(b.dataset.kind)
    }
  }
}

const options = (list, value) =>
  list.map((v) => '<option ' + (v === value ? 'selected' : '') + '>' + esc(v) + '</option>').join('')
const select = (attrs, list, value) => '<select ' + attrs + '>' + options(list, value) + '</select>'
const field = (label, html, hint = '') =>
  '<label class="field">' + esc(label) + '<small>' + esc(hint) + '</small>' + html + '</label>'
const input = (attr, value) => '<input ' + attr + ' value="' + esc(value) + '">'

export function editStep(item, variables, onSave) {
  const spec = library.get(item.kind)
  function draw() {
    const set = spec.sets?.[item.set]
    const fields = set ? [{ label: 'Store result in', type: 'v' }, ...set.fields] : spec.fields
    const hint = set
      ? 'Leave optional parameters blank. Use $variable or =expression. Use $$ or == for a literal prefix.'
      : spec.desktop
        ? 'Enter the window and control details manually. Desktop selectors run on Windows.'
        : spec.group === 'Browser'
          ? 'Enter selectors manually. Browser automation runs from the exported script on Windows.'
          : fields.some((f) => 'sf'.includes(f.type))
            ? 'Use plain text or $variable. Start with $$ for a literal dollar sign.'
            : ''
    let html = hint ? '<p>' + hint + '</p>' : ''
    if (set)
      html += field(
        'Parameter set',
        select(
          'id="set"',
          spec.sets.map((s) => s.name),
          set.name,
        ),
      )
    fields.forEach((f, i) => {
      if (!set && block(spec, i)) return
      const attr = 'data-i="' + i + '"',
        v = item.values[i],
        name = f.label + (f.required ? ' *' : '')
      if (f.type === 'SwitchParameter') {
        html +=
          '<label class="field toggle"><input type="checkbox" ' +
          attr +
          (v ? ' checked' : '') +
          '>' +
          esc(name) +
          '</label>'
        return
      }
      const choices = f.choices?.length ? f.choices : variables
      const kind =
        { v: 'Variable name', n: 'Number', f: 'File or variable', e: 'Expression', s: '', k: '', b: '' }[
          f.type
        ] ?? f.type
      const list = 'options' + i
      const control =
        f.type === 'k'
          ? select(attr, ['Id', 'Name'], v)
          : f.type === 'b' || v.includes('\n')
            ? '<textarea ' + attr + ' spellcheck="false">' + esc(v) + '</textarea>'
            : input(attr + ' autocomplete="off" list="' + list + '"', v) +
              '<datalist id="' +
              list +
              '">' +
              options(choices, '') +
              '</datalist>'
      html += field(name, control, kind)
    })
    if (item.values.some(Array.isArray))
      html += '<p>Drag actions into the branches on the workflow canvas.</p>'
    html += '<small>PowerShell preview</small><pre id="sample"></pre>'
    dialog(spec.label, html, 'Save action', () => {
      const errors = issues(item)
      const problem = errors[0] || scan(statement(item)).errors[0]
      if (problem) return problem
      onSave(item)
    })
    const preview = () => ($('#sample').textContent = statement(item))
    preview()
    for (const el of document.querySelectorAll('#fields [data-i]'))
      el.oninput = () => {
        item.values[el.dataset.i] = el.type === 'checkbox' ? (el.checked ? 'true' : '') : el.value
        preview()
      }
    if (set)
      $('#set').onchange = (e) => {
        const next = step(item.kind, [item.values[0]], e.target.selectedIndex)
        spec.sets[next.set].fields.forEach((f, i) => {
          const prev = set.fields.findIndex((old) => old.label === f.label && f.type === old.type)
          if (prev >= 0) next.values[i + 1] = item.values[prev + 1]
        })
        item = next
        draw()
      }
  }
  draw()
}

export function editInputs(inputs, onSave) {
  dialog(
    'Script inputs',
    '<p>These become parameters at the top of your script. Use plain text for string defaults or =expression for PowerShell.</p><div id="params"></div><button type="button" class="add" id="newInput">' +
      icon('Plus') +
      'Add input</button><pre id="sample"></pre>',
    'Save inputs',
    () => {
      const names = new Set()
      for (const p of inputs) {
        const name = variable(p.name).toLowerCase()
        if (!/^[a-z_]\w*$/i.test(name)) return 'Use a variable name such as Folder.'
        if (names.has(name)) return 'Each input needs a unique name.'
        if (p.value === '=') return 'Add an expression after =.'
        names.add(name)
      }
      const error = scan(paramBlock(inputs)).errors[0]
      if (error) return error
      onSave(inputs)
    },
  )
  const preview = () => ($('#sample').textContent = paramBlock(inputs).trimEnd() || '# No script inputs')
  function draw() {
    $('#params').innerHTML = inputs
      .map(
        (p) =>
          '<div class="param"><div>' +
          field('Name', input('data-key="name"', p.name)) +
          field('Type', select('data-key="type"', types, p.type)) +
          button('Trash2', 'Remove input') +
          '</div><div>' +
          (p.type === 'switch' ? '' : field('Default', input('data-key="value"', p.value))) +
          '<label class="field toggle"><input type="checkbox" data-key="required" ' +
          (p.required ? 'checked' : '') +
          '>Required</label></div></div>',
      )
      .join('')
    document.querySelectorAll('.param').forEach((row, i) => {
      row.querySelector('button').onclick = () => {
        inputs.splice(i, 1)
        draw()
      }
      row.oninput = (e) => {
        const field = e.target.dataset.key
        inputs[i][field] = field === 'required' ? e.target.checked : e.target.value
        if (field === 'type') {
          inputs[i].value = ''
          draw()
        }
        preview()
      }
    })
    preview()
  }
  $('#newInput').onclick = () => {
    inputs.push({ name: '', type: 'string', value: '', required: false })
    draw()
    $('.param:last-child input').focus()
  }
  draw()
}
