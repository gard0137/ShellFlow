# ShellFlow Web

[**Open the editor in your browser**](https://sudokg.github.io/ShellFlow/) · [Get ShellFlow Desktop](https://github.com/sudoKG/ShellFlow/releases/latest) · [Privacy](../PRIVACY.md)

Build a PowerShell workflow in a browser, then download a normal `.ps1` script. The web editor runs entirely on your device. It does not execute scripts or send their contents to a server.

## Try it

[Launch ShellFlow Web](https://sudokg.github.io/ShellFlow/) in a modern browser. No installation or account is required.

- Start with **File report** or choose **Templates → Branches** to explore nested actions. The file name menu creates a blank workflow and renames the current script.
- Search the library with **Ctrl+K**. Click an activity to append it, or drag it onto a connector or into a branch. Use **+** to insert at a specific position. Click a step to edit it, or use the three-dot menu to move, duplicate or delete it.
- Use **Inputs** for typed script parameters, defaults and required values. Use **Read pipeline input**, **Write output** and **Return value** for pipeline data and results.
- Edit the highlighted PowerShell directly. **Apply to workflow** (**Ctrl+Enter**) rebuilds the cards. **Discard edits** restores the last visual version. Visual changes are paused while you have unapplied edits. **Export .ps1** (**Ctrl+S**) and **Copy** include the current editor text and required helpers.
- **Open** reads a local UTF-8 or BOM-marked UTF-16 script. Export writes UTF-8 with a BOM and Windows line endings. Review downloaded code before running it in PowerShell.

## Scope and privacy

This version supports authoring. Desktop recording, live selectors, installed-module discovery and PowerShell execution stay in the Windows app. Browser and desktop activities accept manually entered selectors. Their runtime dependencies still apply on the machine running the exported script.

The web importer recognizes ShellFlow's generated patterns. Unrecognized statements appear as PowerShell code steps. Custom parameter declarations may need to be edited directly. Visual edits can reformat imported code. Keep the original file when editing complex hand-written scripts. Validation checks required fields, variable names and basic delimiter balance. Use PowerShell for full syntax and runtime checks.

Local autosave keeps the current workflow and any unapplied edits in browser storage as plain text. Use the file name menu to turn off autosave and remove the stored draft before working with sensitive data. Avoid storing secrets in scripts. Browser storage can be cleared, disabled or scoped to a particular file location. Export scripts you want to keep. Undo history is session-only.

## Development

With Node.js 22 and npm installed, run these commands from the repository root.

```sh
cd web
npm ci
npm run build
```

Open **dist/index.html** in Chrome or Edge. You can copy that one file to another machine, open it offline or serve it from any static host. The desktop build is independent of these steps.

The [Pages workflow](../.github/workflows/pages.yml) rebuilds the web app on changes to its source or shared resources on `main`. It runs the workflow tests and offline Chrome checks before publishing only `web/dist` to GitHub Pages. Maintainers can also run it manually from **Actions → ShellFlow Web** on `main`. Windows binaries stay on [GitHub Releases](https://github.com/sudoKG/ShellFlow/releases).

The build reads activities and integration templates from `../src`, embeds the existing runtime helpers, and uses the desktop examples as templates. `Commands.txt` is a checked-in snapshot of the desktop command metadata, with 265 commands and 669 parameter sets. To refresh it, review and copy `build/Commands.txt` from a trusted Windows desktop build, then rebuild the web editor.

Run the following in `web/`.

```sh
npm test
npm run test:browser
```

The first command builds the standalone file and tests the catalog, import, nested blocks, quoting and helpers. The browser test uses an installed Chrome, Edge or Chromium in an isolated offline profile. Set `CHROME_PATH` to its executable if needed. Screenshots and generated test fixtures go into the ignored `.test/` directory.

After both tests, optionally check the generated files in Windows PowerShell 5.1 with an existing desktop build.

```powershell
.\tests\Verify-Desktop.ps1 -DesktopExe ..\build\ShellFlow.exe
```

The check parses the fixtures and compares their helper wrapping with the desktop implementation. **Do not execute the generated test fixtures.** They include sample actions from across the catalog.
