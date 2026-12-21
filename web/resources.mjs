import { readFileSync } from 'node:fs'

export const read = (name) =>
  readFileSync(new URL(name, import.meta.url), 'utf8')
    .replace(/^\uFEFF/, '')
    .replace(/\r\n?/g, '\n')
const source = (name) => read('../src/' + name).trimEnd() + '\n'

export const resources = {
  activities: source('Activities.txt') + source('Integrations.txt'),
  commands: read('Commands.txt'),
  helpers: ['Runtime', 'Windows', 'Dialogs', 'Workbook', 'Files', 'Excel', 'Browser', 'Child'].map((name) =>
    source(name + '.ps1'),
  ),
  examples: Object.fromEntries(
    ['File report', 'Names', 'Branches', 'Pipeline'].map((name) => [
      name,
      read('../examples/' + name + '.ps1').trimEnd(),
    ]),
  ),
}
