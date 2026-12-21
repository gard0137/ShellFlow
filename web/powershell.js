import { actions, library, content, statement, step, decode, quote, variable } from './catalog.js'

// A lexical scan only. Keep offsets intact so delimiters in comments, strings and
// here-strings cannot split the surrounding workflow or request runtime helpers.
export function scan(text) {
  const mask = text.split(''),
    stack = [],
    ends = new Map(),
    splits = [],
    errors = []
  const pairs = { '(': ')', '[': ']', '{': '}' }
  let line = 1
  for (let i = 0; i < text.length; i++) {
    const c = text[i],
      next = text[i + 1]
    if (c === '\n') {
      line++
      if (!stack.length && text[i - 1] !== '|') splits.push(i)
      continue
    }
    const here = c === '@' && /['"]/.test(next) && text[i + 2] === '\n'
    if (c === '#' || (c === '<' && next === '#') || here || c === "'" || c === '"' || c === '\x60') {
      let end = i + 1
      if (c === '#') {
        end = text.indexOf('\n', i)
        if (end < 0) end = text.length
      } else if (c === '\x60') end++
      else if (here || c === '<') {
        const marker = here ? '\n' + next + '@' : '#>'
        end = text.indexOf(marker, i + 2)
        if (end < 0) {
          errors.push('Unclosed ' + (here ? 'here-string' : 'comment') + ' on line ' + line)
          end = text.length
        } else end += marker.length
      } else {
        while (end < text.length) {
          if ((c === '"' && text[end] === '\x60') || (text[end] === c && text[end + 1] === c)) end += 2
          else if (text[end] === c) break
          else end++
        }
        if (end >= text.length) errors.push('Unclosed quote on line ' + line)
        end++
      }
      for (let j = i; j < end && j < text.length; j++) {
        if (text[j] === '\n') line++
        mask[j] = ' '
      }
      i = end - 1
    } else if (pairs[c]) stack.push({ i, c, line })
    else if (')]}'.includes(c)) {
      const open = stack.pop()
      if (open && pairs[open.c] === c) ends.set(open.i, i)
      else errors.push('Unexpected ' + c + ' on line ' + line)
    }
  }
  if (stack.length) errors.push('Unclosed ' + stack.at(-1).c + ' on line ' + stack.at(-1).line)
  return { mask: mask.join(''), ends, splits, errors }
}

const single = /^'(?:''|[^'])*'$/
function command(raw) {
  const start = /^(?:\$(\w+) = )?([a-z][\w]*-[a-z]\w*)\b/i.exec(raw)
  const spec = start && library.get(start[2])
  if (!spec?.sets) return
  const { mask, ends } = scan(raw)
  for (const [idx, set] of spec.sets.entries()) {
    const item = step(spec.kind, [start[1] || ''], idx)
    let pos = start[0].length
    while (pos < raw.length) {
      const m = /^ -(\w+)/.exec(raw.slice(pos))
      const index = m ? set.fields.findIndex((f) => f.label === m[1]) : -1
      if (index < 0) break
      pos += m[0].length
      let v = 'true'
      if (set.fields[index].type !== 'SwitchParameter') {
        if (raw[pos++] !== ' ') break
        if (raw[pos] === '(' && ends.has(pos)) {
          v = '=' + raw.slice(pos + 1, ends.get(pos))
          pos = ends.get(pos) + 1
        } else {
          const next = mask.indexOf(' -', pos)
          const value = raw.slice(pos, next < 0 ? raw.length : next)
          if (!single.test(value) && !/^\$\w+$/.test(value)) break
          v = decode(value).replace(/^=/, '==')
          pos += value.length
        }
      }
      item.values[index + 1] = v
    }
    if (statement(item) === raw && set.fields.every((f, i) => !f.required || item.values[i + 1])) return item
  }
}

function control(raw, depth) {
  const match = /^(if|foreach|while|try)\s*([({])/i.exec(raw)
  if (!match || depth > 40) return
  const { ends } = scan(raw)
  let at = match[0].length - 1,
    kind = match[1].toLowerCase(),
    values = []
  if (kind !== 'try') {
    if (raw[at] !== '(' || !ends.has(at)) return
    const expr = raw.slice(at + 1, ends.get(at)).trim()
    at = ends.get(at) + 1
    if (kind === 'foreach') {
      const loop = /^\$(\w+)\s+in\s+(.+)$/i.exec(expr)
      if (!loop) return
      const repeat = /^1\.\.\((\d+|\$\w+)\)$/.exec(loop[2])
      kind = repeat ? 'Repeat' : 'For'
      values = [loop[1], repeat ? repeat[1] : loop[2]]
    } else {
      kind = kind === 'if' ? 'If' : 'While'
      values = [expr]
    }
  } else kind = 'Try'
  function body() {
    while (/\s/.test(raw[at] || '')) at++
    if (raw[at] !== '{' || !ends.has(at)) return false
    values.push(parseSteps(raw.slice(at + 1, ends.get(at)).trim(), depth + 1))
    at = ends.get(at) + 1
    return true
  }
  if (!body()) return
  if (kind === 'Try' || (kind === 'If' && at !== raw.length)) {
    const next = (kind === 'Try' ? /^\s*catch\b/i : /^\s*else\b/i).exec(raw.slice(at))
    if (!next) return
    if (kind === 'If') kind = 'Else'
    at += next[0].length
    if (!body()) return
  }
  if (at === raw.length) return step(kind, values)
}

let patterns
function recognize(raw, depth) {
  const flow = control(raw, depth)
  if (flow) return flow
  patterns ??= actions.filter((a) => a.regex).sort((a, b) => b.template.length - a.template.length)
  if (raw.length < 8192) {
    for (const spec of patterns) {
      const m = spec.regex.exec(raw)
      if (!m) continue
      const item = step(
        spec.kind,
        spec.fields.map((f, i) => {
          const value = m.groups['p' + i]
          return 'sf'.includes(f.type) ? decode(value) : value
        }),
      )
      if (statement(item) === raw) return item
    }
    const call = command(raw)
    if (call) return call
  }
  return step('Script', [raw])
}

export function parseSteps(text, depth = 0) {
  const items = []
  const { errors, splits } = scan(text)
  if (errors.length || splits.length > 1500 || /@["']\n|\x60\n|\|\s*\n/.test(text))
    return [step('Script', [text])]
  let from = 0
  for (const end of [...splits, text.length]) {
    const raw = text.slice(from, end).trim()
    from = end + 1
    if (raw) items.push(recognize(raw, depth))
  }
  return items
}

export const types = [
  'string',
  'int',
  'long',
  'double',
  'decimal',
  'bool',
  'switch',
  'datetime',
  'string[]',
  'object',
]
export function paramBlock(inputs) {
  if (!inputs.length) return ''
  return (
    'param(\n' +
    inputs
      .map(({ name, type, value, required }) => {
        let field = (required ? '[Parameter(Mandatory=$true)]' : '') + '[' + type + ']$' + variable(name)
        if (value !== '' && type !== 'switch')
          field +=
            ' = ' +
            (value.startsWith('=')
              ? value.slice(1)
              : type === 'string' || type === 'datetime'
                ? quote(value)
                : value)
        return '    ' + field
      })
      .join(',\n') +
    '\n)\n\n'
  )
}

function header(text) {
  const start = /^\s*param\s*\(/i.exec(text)
  if (!start) return null
  const at = start[0].length - 1,
    end = scan(text).ends.get(at)
  if (end === undefined) return null
  const args = text.slice(at + 1, end)
  const { mask, ends } = scan(args)
  const inputs = []
  let from = 0
  for (let i = 0; i <= args.length; i++) {
    if (ends.has(i)) {
      i = ends.get(i)
      continue
    }
    if (i !== args.length && mask[i] !== ',') continue
    const m = /^(?:(\[Parameter\(Mandatory=\$true\)\])\s*)?\[([\w[\]]+)\]\$(\w+)(?:\s*=\s*([\s\S]+))?$/i.exec(
      args.slice(from, i).trim(),
    )
    if (!m || !types.includes(m[2].toLowerCase())) return null
    const type = m[2].toLowerCase(),
      raw = m[4] || ''
    let value = raw
    if (raw && ['string', 'datetime'].includes(type)) {
      value = single.test(raw) ? raw.slice(1, -1).replace(/(['‘’‚‛])\1/g, '$1') : '=' + raw
      if (!value || value.startsWith('=')) value = '=' + raw
    }
    if (type === 'switch' && raw) return null
    inputs.push({ name: m[3], type, required: !!m[1], value })
    from = i + 1
  }
  return { inputs, end: end + 1 }
}

export function parse(text) {
  const params = header(text)
  const body = text.slice(params?.end || 0)
  return { inputs: params?.inputs || [], steps: parseSteps(body) }
}

export function compose(doc) {
  return paramBlock(doc.inputs) + doc.steps.map(statement).join('\n')
}

const start = '# ShellFlow browser lifetime\ntry {\n'
const end =
  '\n} finally { foreach ($flowSession in @($script:FlowSessions)) { Stop-FlowBrowser $flowSession } }\n# End ShellFlow browser lifetime'

export function wrap(body) {
  const { mask, ends } = scan(body)
  const element = /-FlowElement/i.test(mask),
    excel = /-FlowExcel\b/i.test(mask)
  const needs = [
    element || /\b(?:Set|Get|Read|Invoke|Select|Wait|Show|Test|Find)-Ui[a-z]+\b/i.test(mask),
    element || /-FlowWindow\b/i.test(mask),
    /-FlowDialog\b/i.test(mask),
    excel || /-FlowWorkbook\b/i.test(mask),
    /-FlowFile\b/i.test(mask),
    excel,
    /-FlowBrowser\b|\bConnect-FlowTab\b/i.test(mask),
    /-FlowChild\b/i.test(mask),
  ]
  const modules = content.helpers.filter((s, i) => needs[i] && !body.includes(s.split('\n')[0]))
  if (!modules.length) return body
  const prefix = /^(?:[ \t]*(?:#.*|using[ \t]+.*)?\n)*/i.exec(body)[0]
  const param = /^\s*(?:\[CmdletBinding\([^\]]*\)\]\s*)?param\s*\(/i.exec(mask.slice(prefix.length))
  const at = param ? ends.get(prefix.length + param[0].length - 1) : null
  let pos = at != null ? at + 1 : prefix.length
  const named = /^\s*(begin|process|end)\s*\{/i.exec(mask.slice(pos))
  if (named) {
    if (named[1].toLowerCase() !== 'begin')
      throw Error('Add a begin block for the ShellFlow helper functions.')
    pos += named[0].length
  }
  let tail = body.slice(pos)
  if (!named && modules.includes(content.helpers[6])) tail = start + tail + end
  return body.slice(0, pos) + (pos ? '\n' : '') + modules.join('\n') + tail
}

export function unwrap(text) {
  let body = text.replace(/^\uFEFF/, '').replace(/\r\n?/g, '\n')
  const original = body
  const guard = body.indexOf(start)
  if (guard >= 0 && body.trimEnd().endsWith(end) && body.includes(content.helpers[6]))
    body = body.slice(0, guard) + body.slice(guard + start.length, body.lastIndexOf(end))
  for (const helper of [...content.helpers].reverse()) {
    const at = body.indexOf(helper)
    if (at < 0) continue
    body = body.slice(0, body[at - 1] === '\n' ? at - 1 : at) + body.slice(at + helper.length)
  }
  // Exact round-trip check protects helpers inside quoted examples, or edited runtimes.
  if (original !== body) {
    try {
      if (wrap(body) !== original) return original
    } catch {
      return original
    }
  }
  return body
}
