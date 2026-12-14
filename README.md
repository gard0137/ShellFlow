# FlowShell Studio

A native Windows proof of concept for building PowerShell automations by recording, dragging actions, or editing the script. The workflow is one runnable `.ps1` file. The editor and the sample Order desk are in **FlowShell.exe**.

![FlowShell Studio showing the sample workflow and its PowerShell source](Preview.png)

## Run from source

On 64-bit Windows with Windows PowerShell 5.1 and .NET Framework 4.8, open PowerShell in the cloned repository and run

```powershell
.\Build.ps1
.\FlowShell.exe
```

The build uses the Windows .NET Framework compiler. Git ignores generated binaries and personal workflow scripts saved at the repository root. Place examples intended for sharing in `examples/` after checking them for private data.

## Try it in a minute

1. Open **FlowShell.exe** and click **Run workflow** (F5). Order desk filters down to three pending orders. The Output pane shows the four columns that PowerShell actually read from the grid.
2. Click **New** and **Record**. Type `Paid` in Order desk, click **Filter**, click a cell in the grid, then click **Stop recording**. The recorder appends actions. A final table capture adds a display step automatically.
3. Click **Reset** while recording is off, then **Run workflow**. Expect two paid orders.
4. Click the first card and change the text to `Shipped`. Or open **PowerShell**, replace `'Paid'` with `'Shipped'`, and press **Ctrl+Enter**. Run again for one order.
5. Drag a **Wait** action between Filter and Extract table, or drag cards by their handles to reorder. Click a card to edit it. **Undo** rolls back a workflow change.
6. Choose **Save .ps1**, then **Open** the file again. Use **Load example** to restore the original demo.

The table is captured as an array of PowerShell objects in `$rows`. For example, replace the last line with the following to sort the results and print two columns.

```powershell
$rows | Sort-Object Customer | Select-Object Customer, Total
```

For CSV text in the Output pane, use `$rows | ConvertTo-Csv -NoTypeInformation`. To write a file, use `Export-Csv` with your chosen path.

## Pick a real Windows control

Open the target window. Click **Pick element**, switch windows if needed, and hover over an editable field, button, or grid. Wait for the purple outline. Press **F8** to review the detected action and its selector, or **Esc** to cancel. Fill in the value or output variable and click **Add step**. Repeat for each target. Picking describes an action. It does not perform it until you run the workflow. Add a **Script** step to display extracted rows.

Automatic recording is scoped to the built-in Order desk. Desktop picking uses Windows UI Automation and looks up the exact top-level window title and a unique automation ID or accessible name. The target must be open and accessible. Multiple matches fail. If an app changes its title or identifiers, edit the card. Slow apps may need a Wait step. Custom-drawn controls, many web tables and virtualized grids may not expose the needed patterns. There is no OCR or browser extension.

## How the script works

Each save includes the body shown in the PowerShell pane, inside `function Invoke-Workflow`, followed by ordinary helper functions and the call to run it. There is no project database or sidecar. In a Windows PowerShell terminal in this folder, with one copy of FlowShell open as the sample target, run

```powershell
powershell.exe -NoProfile -File ".\examples\Pending orders.ps1"
```

For external-only workflows the editor can be closed. The target applications must still be running on the interactive Windows desktop. In the editor, F5 runs a temporary copy in a new Windows PowerShell process. Save first to use the saved script's directory for `$PSScriptRoot`. Output appears when the process finishes. Stop ends the runner and cannot undo actions already performed.

**Review scripts before running.** Custom PowerShell runs with your normal permissions. Entered text is stored in plain text, so keep passwords and secrets out of workflows.

The editor parses the action body with the PowerShell syntax tree. It recognizes literal calls in the generated forms and leaves other statements as PowerShell cards. Comments or advanced script structure can keep the entire body in one code card. When using an external editor, edit inside `Invoke-Workflow` and leave the wrapper and runtime intact for reopening. For unrelated scripts, paste compatible statements into the PowerShell pane.

## Build and test

Designed for 64-bit Windows with Windows PowerShell 5.1 and .NET Framework 4.8. No package downloads are required. Close the editor before rebuilding. From this folder run

```powershell
.\Build.ps1
.\Test.ps1
```

The integration test opens a small temporary target window. It checks card parsing, editing, reordering, undo, script round trips, recorded input, standalone execution, real grid extraction, and external control selection and replay. Test output and WPF previews are written to `.test`. The executable is an unsigned local demo.
