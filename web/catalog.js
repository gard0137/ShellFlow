export const library = new Map()
export const actions = [],
  commands = []
export const isVar = (s) => /^\$[a-z_]\w*$/i.test(s)
export const quote = (s) => "'" + s.replace(/['‘’‚‛]/g, '$&$&') + "'"
export const literal = (s) => (isVar(s) ? s : quote(s.startsWith('$$') ? s.slice(1) : s))
export const decode = (s) =>
  s.startsWith("'")
    ? s
        .slice(1, -1)
        .replace(/(['‘’‚‛])\1/g, '$1')
        .replace(/^\$/, '$$$$')
    : s
export const block = (spec, i) => spec.fields[i].type === 'b' && spec.kind !== 'Script'
export const variable = (s) => s.replace(/^\$/, '')
export const content = {}
const pattern = {
  s: "'(?:''|[^'])*'|\\$[a-zA-Z_]\\w*",
  v: '[a-zA-Z_]\\w*',
  k: 'Id|Name',
  n: '\\d+|\\$[a-zA-Z_]\\w*',
  e: '[\\s\\S]+?',
}
function recognizer(template, fields) {
  const escaped = template.replace(/[.*+?^$\x7B\x7D()|[\]\\]/g, '\\$&')
  return new RegExp(
    '^' +
      escaped.replace(/~(\d+)/g, (_, i) => '(?<p' + i + '>' + (pattern[fields[i].type] || pattern.s) + ')') +
      '$',
  )
}

export function initialize(resources) {
  Object.assign(content, resources)
  let group
  for (const line of resources.activities.split('\n')) {
    if (!line || line.startsWith('#')) continue
    if (line.startsWith('@')) {
      group = line.slice(1).split('^')[0]
      continue
    }
    let [kind, label, template, ...fields] = line.split('^')
    const desktop = template.includes('!target')
    if (desktop) fields.unshift('sWindow title', 'kMatch by=Id', 'sControl identifier')
    template = template.replace('!target', '-Window ~0 -~1 ~2').replaceAll('\\n', '\n')
    fields = fields.map((f) => {
      const [label, ...value] = f.slice(1).split('=')
      return { type: f[0], label, value: value.join('=') }
    })
    const regex = fields.some((f) => f.type === 'b') ? null : recognizer(template, fields)
    const spec = { kind, label, group, fields, template, desktop, regex }
    actions.push(spec)
    library.set(kind, spec)
  }
  for (const line of resources.commands.trim().split('\n')) {
    const [kind, name, params, module] = line.split('|')
    if (!library.has(kind)) {
      const spec = { kind, label: kind, group: module.replace('Microsoft.PowerShell.', ''), sets: [] }
      library.set(kind, spec)
      commands.push(spec)
    }
    const fields = params
      .split(',')
      .filter(Boolean)
      .map((f) => {
        const [label, type, required, choices] = f.split(':')
        return { label, type, required: required === '1', choices: choices.split(';').filter(Boolean) }
      })
    library.get(kind).sets.push({ name, fields })
  }
  for (const spec of library.values()) {
    const fields = spec.fields || spec.sets.flatMap((set) => set.fields)
    spec.search = [spec.label, spec.group, spec.template, ...fields.map((f) => f.label)]
      .join(' ')
      .toLowerCase()
  }
}

export function step(kind, values = [], set = 0) {
  const spec = library.get(kind)
  const defaults = spec.sets
    ? ['', ...spec.sets[set].fields.map(() => '')]
    : spec.fields.map((f, i) => (block(spec, i) ? [] : f.value))
  return { kind, set, values: Object.assign(defaults, values) }
}

export function statement(item) {
  const { kind, values, set } = item
  const spec = library.get(kind)
  if (spec.sets) {
    let text = (values[0] ? '$' + variable(values[0]) + ' = ' : '') + kind
    spec.sets[set].fields.forEach((f, i) => {
      const v = values[i + 1]
      if (!v) return
      text += ' -' + f.label
      if (f.type !== 'SwitchParameter') {
        text +=
          ' ' +
          (v.startsWith('==') ? quote(v.slice(1)) : v.startsWith('=') ? '(' + v.slice(1) + ')' : literal(v))
      }
    })
    return text
  }
  return spec.template.replace(/~(\d+)/g, (_, i) => {
    const value = values[i],
      type = spec.fields[i].type
    if (Array.isArray(value))
      return value
        .map(statement)
        .join('\n')
        .replace(/^(?=.)/gm, '    ')
    if (type === 's' || type === 'f') return literal(value)
    return type === 'v' ? variable(value) : value
  })
}

export function issues(item) {
  const spec = library.get(item.kind)
  const result = []
  const checkVar = (v) => {
    if (!/^\$?[a-z_]\w*$/i.test(v)) result.push('Enter a variable name such as result.')
  }
  if (spec.sets) {
    if (item.values[0]) checkVar(item.values[0])
    spec.sets[item.set].fields.forEach((f, i) => {
      if (f.required && !item.values[i + 1]) result.push('Provide -' + f.label + '.')
      if (item.values[i + 1] === '=') result.push('Add an expression for -' + f.label + '.')
    })
  } else
    spec.fields.forEach(({ type, label }, i) => {
      const v = item.values[i]
      if (Array.isArray(v)) return
      if (type === 'v') checkVar(v)
      else if (type === 'n' && !/^(\d{1,9}|\$[a-z_]\w*)$/i.test(v))
        result.push(label + ' needs a whole number or $variable.')
      else if (
        !v.trim() &&
        (type !== 's' ||
          (spec.desktop && i < 3) ||
          ['CSS selector', 'URL or local HTML path'].includes(label))
      )
        result.push('Enter a value for ' + label + '.')
    })
  return result
}
