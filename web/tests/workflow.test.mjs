import test from 'node:test'
import assert from 'node:assert/strict'
import { writeFileSync, mkdirSync } from 'node:fs'
import { resources } from '../resources.mjs'
import { initialize, actions, commands, step, statement, issues } from '../catalog.js'
import { parse, compose, scan, wrap, unwrap } from '../powershell.js'

initialize(resources)
mkdirSync('.test', { recursive: true })

test('all activity templates are editable after reopening', () => {
  assert.equal(actions.length, 200)
  const statements = []
  for (const spec of actions) {
    const item = step(spec.kind)
    spec.fields.forEach((f, i) => {
      if (item.values[i] === '') item.values[i] = { v: 'result', e: '$value', n: '3' }[f.type] || 'sample'
    })
    const raw = statement(item)
    const restored = parse(unwrap(wrap(raw)))
    assert.equal(restored.steps[0].kind, spec.kind, raw)
    assert.equal(compose(restored), raw)
    statements.push(raw)
  }
  // Fixture for the optional Windows parser check. Never execute these scripts.
  writeFileSync('.test/all-activities.ps1', '\uFEFF' + wrap(statements.join('\n')).replaceAll('\n', '\r\n'))
})

test('command parameter sets recompose, including equivalents recognized as activities', () => {
  assert.equal(commands.length, 265)
  for (const cmd of commands)
    for (const [idx, set] of cmd.sets.entries()) {
      const item = step(
        cmd.kind,
        ['result', ...set.fields.map((f) => (f.type === 'SwitchParameter' ? 'true' : "Sam's -Name"))],
        idx,
      )
      const raw = statement(item)
      const restored = parse(raw)
      assert.notEqual(restored.steps[0].kind, 'Script', raw)
      assert.equal(compose(restored), raw)
    }
  for (const name of ['$$user', '==text', '$user', '=($item + 1)']) {
    const item = step('Get-Process', ['found', name])
    assert.deepEqual(parse(statement(item)).steps[0], item)
  }
})
test('desktop samples, nested branches, quoted braces and literal variables', () => {
  for (const text of Object.values(resources.examples)) assert.equal(compose(parse(text)), text)
  const item = step('Try', [
    [
      step('For', [
        'i',
        '$items',
        [step('Else', ['$i', [step('Out', ["O'Brien } else {"])], [step('Message', ['$$name'])]])],
      ]),
    ],
    [step('Warn', ['failed'])],
  ])
  assert.deepEqual(parse(statement(item)).steps, [item])
  assert.equal(statement(step('Set', ['name', '$$text'])), "$name = '$text'")
  assert.equal(issues(step('Click')).length, 2)
  assert.ok(issues(step('Wait', ['-1'])).length)
})
test('unknown syntax and quoted data remain source text', () => {
  for (const text of [
    "$value = @'\n{\n'@",
    'Get-UnknownThing | Where-Object { $_.Name }',
    "Write-Host 'Start-FlowBrowser' # Invoke-UiClick",
  ]) {
    assert.equal(wrap(text), text)
    assert.equal(compose(parse(text)), text)
  }
  assert.equal(scan("if ($true) { # comment }\n'{' }").errors.length, 0)
  assert.ok(scan('if ($true) {').errors.length)
  assert.ok(scan("'missing").errors.length)
})
test('embed dependencies after parameters and strip only unmodified helpers', () => {
  const body = compose({
    inputs: [{ name: 'Url', type: 'string', value: '', required: true }],
    steps: [
      step('WebStart', ['browser', '$Url']),
      step('WebTable'),
      step('XRows'),
      step('Click', ['App', 'Name', 'Button']),
    ],
  })
  const output = wrap(body)
  assert.ok(output.startsWith('param('))
  assert.ok(output.includes('finally { foreach ($flowSession'))
  for (const i of [0, 3, 5, 6]) assert.ok(output.includes(resources.helpers[i]))
  assert.equal(unwrap(output), body)
  assert.equal(unwrap('\uFEFF' + output.replaceAll('\n', '\r\n')), body)
  const modified = output.replace('UI Automation v2', 'UI Automation modified')
  assert.equal(unwrap(modified), modified)
  const example = "$sample = @'\n" + resources.helpers[0] + "'@"
  assert.equal(unwrap(example), example)
  const named = "param([string]$title)\nbegin {\n}\nprocess {\nInvoke-UiClick -Window $title -Id 'button'\n}"
  assert.match(wrap(named), /begin \{\n#region ShellFlow/)
  assert.equal(unwrap(wrap(named)), named)
})
