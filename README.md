# FlowShell Studio

Build, edit and run PowerShell automations on Windows. The workflow is a single readable `.ps1` file. Use a visual card for common operations, open the command browser for native cmdlets, or write PowerShell directly.

![FlowShell Studio with activities, workflow, PowerShell and output](Preview.png)

## Start

Use 64-bit Windows with Windows PowerShell 5.1 and .NET Framework 4.8. In the portable package, open `build\FlowShell.exe`. To build from the repository, run the following in PowerShell from the repository root. Close any running copy of the current build first.

```powershell
.\Build.ps1
.\build\FlowShell.exe
```

The build uses the Windows .NET Framework compiler and reads command metadata from locally installed Windows modules under the Windows PowerShell installation directory. It needs no package downloads. The executable is unsigned.

## First workflow

1. Click **Example** to load the name-cleaning workflow. Press **F5** and enter `Asha, Jo, Asha, Alex` for Names. Leave Separator blank to use its default. The output should contain Alex, Asha and Jo.
2. Click a workflow card to edit it, or drag an action from the left to insert it. The arrow on a card that assigns a variable inserts a **Write output** step for that variable. Use the other icons to duplicate or remove the step.
3. Use **Inputs** to add a parameter. Choose the type, optional default, and whether a value is required. FlowShell generates a native `param(...)` block. The run dialog accepts one value per line for arrays. Changes made in this dialog apply only to that run.
4. Edit the PowerShell pane and press **Ctrl+Enter** to refresh the workflow. Click **Save .ps1** to choose a destination. **Copy** in the PowerShell pane includes any desktop helper functions.
5. Open the saved script in another editor or call it directly from PowerShell. No FlowShell process is needed to run it.

## Inputs and output

Use **Write output** or an ordinary PowerShell expression to return values. **Write message** prints to the host. **Display table** formats objects for display, so use it as a final presentation step. The Output pane shows the running process's text. Calling a saved script from PowerShell preserves pipeline objects.

```powershell
.\examples\Names.ps1 -Names 'Zoe|Jo|Zoe' -Separator '|'
$report = & '.\examples\File report.ps1' -Folder .\src -Filter '*.cs'
$report | Select-Object Name, Length
'green', 'blue' | .\examples\Pipeline.ps1 -Prefix Color -Uppercase
```

Press **Shift+F5** for the pipeline input box. Each line becomes one input string. **Read pipeline input** collects items in a variable. The visual parameter editor supports string, integer, double, switch, date/time and string array types. Edit more advanced declarations and validation attributes directly in the PowerShell pane.

## Activity library

- **Actions** has 165 cards, including spreadsheet tables, file waits, prompts, window controls, text and date transformations, lists and dictionaries. Use **Ctrl+F** to search across names, PowerShell commands and field labels.
- **Commands** includes 265 commands on the test machine (234 cmdlets and 31 functions). Use the module filter or search for a parameter such as `DestinationPath`. The catalog includes the management and utility modules plus selected commands from Core, Archive, Diagnostics, Host, PrintManagement, International, ScheduledTasks, Storage, CimCmdlets, PnpDevice and BitsTransfer. Availability depends on installed modules at build and run time. Some commands overlap with the action cards. Choose a parameter set before entering values. Asterisks mark required parameters. Fields offer variables, enum names and validation choices when available. Empty optional parameters are omitted.
- In text fields, type plain text or use a variable such as `$result`. Start with `$$` for a literal dollar sign. Expression fields accept PowerShell directly. Cmdlet fields additionally accept `=expression` and `==` for a literal leading equals sign.
- **If**, **If / else**, **For each**, **Repeat**, **While** and **Try / catch** show their child actions as nested cards. Drag into an empty branch or between its cards. Edit, duplicate, reorder, send to output or remove child actions just like top-level actions. Moving the parent carries the whole block. The card count includes children. Try [Branches.ps1](examples/Branches.ps1) for a loop with two branches. The visual editor expands up to 24 levels. More complex PowerShell such as `elseif` chains or typed catches can stay in a code card.
- A script can contain code outside the library. The editor recognizes supported statement forms and keeps other statements as code cards. Advanced named blocks and custom commands may stay in one card. Visual edits can normalize formatting. Keep a backup when editing existing scripts, especially signed ones.

## Desktop automation

Start the target app. Drag **Get text**, **Select list item** or another desktop action onto the workflow, then click **Pick element** in its form. Alternatively use the workflow's picker to suggest an action. Hover over the control, wait for the purple outline and press **F8**. Review the title, identifier, action and result variable. Use **Esc** to cancel. The picker adds one step at a time.

### Record a sequence

1. Click **Record** and hover over a different application window. Press **F8 once** when the window is highlighted. Wait for the recorder toolbar.
2. Interact normally with the selected window. FlowShell collects UI Automation events for supported clicks, text changes, list selections and checkbox changes. Consecutive edits in a single field become one **Set text** step. To add an explicit read, hover over supported text or a grid and press **F8** while recording.
3. Use **Pause** or turn off **Capture text** before entering private data. The recorder does not collect raw keystrokes. It skips password controls identified by Windows. Ordinary field values can contain sensitive information and will appear in the script. Apps can also emit events for changes made by their own code.
4. Click **Stop** or press **F9**. Uncheck unwanted actions and edit text values before choosing **Add to workflow**. Cancelling discards the recording. One Undo removes the whole batch. Replay begins only when you run the workflow.

Recording is scoped to one window. Separate popups, dynamic titles, controls without stable selectors and apps that do not expose Windows UI Automation events may require manual steps. Use **Pick element** for individual corrections. The toolbar shows the hotkeys that are available.

Desktop actions use Windows UI Automation. They require an interactive desktop, an open window with the specified title and one accessible match by automation ID or name. Select list items by their accessible text. Custom-drawn, virtualized and web controls may lack the required patterns. Password fields are excluded from text capture. The script includes UI helpers only when needed. Original FlowShell v1 files with their original runtime can be imported. Re-pick any steps that targeted the retired sample window.

## Excel, file waits and dialogs

**Read Excel table** uses the first populated row as column headers. Leave the sheet name blank to read the first sheet. You can also list worksheet names and read a single cell such as `B3`. **Create Excel workbook** writes named object properties as columns to a new, single-sheet `.xlsx` file. It refuses to overwrite existing files. No Excel installation is required. These actions read cell values and cached formula results. They do not calculate formulas or reproduce workbook styles. Date-formatted numeric cells can appear as serial numbers. The reader limits individual XML parts to 32 MiB.

**Wait for file** and **Wait for file removal** check presence, not whether a download has finished writing. **Dialogs** supports text and confirmation prompts, messages, folder selection and file selection. These require an interactive desktop. Helpers required by a workflow are embedded on save, so keep those regions intact when editing externally.

## Running and testing

**Review code before running it.** Scripts run with your normal permissions. Defaults and literal fields are saved in plain text. Keep credentials and personal data out of shared scripts. A run uses a temporary snapshot in a separate Windows PowerShell process with no profile and no console prompts. Saved workflows run in their file directory. Unsaved workflows use the executable directory as the working directory and a temporary script path. **Stop** ends the runner. It cannot reverse earlier actions or stop independently launched apps.

Run `.\Test.ps1` after building. It opens a temporary test window, checks action and command parsing, and executes representative workflows for parameters, pipeline output, nested branches, tabular data, dialogs, file waits, recording, replay and UI Automation. It writes diagnostic output and a preview under `.test`. It does not execute every native cmdlet or call a live web service.

The source lives under `src`. Add activity templates to `Activities.txt`, desktop helpers to `Runtime.ps1` and regression checks to `Tests.cs`. Pass a `.ps1` file path as the only argument to the executable to open it without running it. Root-level personal scripts, build outputs and test data are ignored by Git. Put reviewed examples under `examples`.
