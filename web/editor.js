import { EditorView, keymap, lineNumbers, highlightActiveLine } from '@codemirror/view'
import { history, historyKeymap, defaultKeymap, indentWithTab } from '@codemirror/commands'
import { StreamLanguage, syntaxHighlighting, HighlightStyle, bracketMatching } from '@codemirror/language'
import { tags as t } from '@lezer/highlight'
import { powerShell } from '@codemirror/legacy-modes/mode/powershell'

const syntax = HighlightStyle.define([
  { tag: [t.keyword, t.operator, t.typeName, t.modifier], color: '#c9a7ff' },
  { tag: [t.variableName, t.name], color: '#87d8ff' },
  {
    tag: [t.standard(t.variableName), t.function(t.variableName), t.special(t.variableName)],
    color: '#ffcc87',
  },
  { tag: [t.string, t.regexp], color: '#8be2be' },
  { tag: t.comment, color: '#93a1bd' },
  { tag: [t.number, t.bool, t.atom], color: '#ffb696' },
  { tag: [t.attributeName, t.propertyName], color: '#bdacf9' },
])

export function createEditor(onChange) {
  let updating = false
  const view = new EditorView({
    parent: document.querySelector('#code'),
    extensions: [
      EditorView.theme(
        {
          '&': { color: '#e2e6ff' },
          '.cm-activeLine': { backgroundColor: '#ffffff06' },
          '.cm-content': { caretColor: '#fff' },
          '&.cm-focused .cm-content ::selection, .cm-content ::selection': { backgroundColor: '#534e83' },
        },
        { dark: true },
      ),
      EditorView.contentAttributes.of({ 'aria-label': 'PowerShell source', spellcheck: 'false' }),
      lineNumbers(),
      EditorView.lineWrapping,
      highlightActiveLine(),
      history(),
      bracketMatching(),
      StreamLanguage.define(powerShell),
      syntaxHighlighting(syntax),
      keymap.of([...defaultKeymap, ...historyKeymap, indentWithTab]),
      EditorView.updateListener.of((update) => {
        const state = update.state,
          cursor = state.selection.main.head,
          line = state.doc.lineAt(cursor)
        document.querySelector('#line').textContent =
          'Ln ' + line.number + ', Col ' + (cursor - line.from + 1)
        if (!updating && update.docChanged) onChange(state.doc.toString())
      }),
    ],
  })
  return {
    show(text) {
      if (view.state.doc.toString() === text) return
      updating = true
      view.dispatch({
        changes: { from: 0, to: view.state.doc.length, insert: text },
        selection: { anchor: 0 },
      })
      updating = false
    },
    focus() {
      view.focus()
    },
  }
}
