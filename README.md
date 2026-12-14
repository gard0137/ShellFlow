# FlowShell Studio

Build, edit and run PowerShell automations on Windows. The workflow is a single readable `.ps1` file. Use a visual card for common operations, open the command browser for native cmdlets, or write PowerShell directly.

![FlowShell Studio with activities, workflow, PowerShell and output](Preview.png)

## Start

Use 64-bit Windows with Windows PowerShell 5.1 and .NET Framework 4.8. In the portable package, open `build\FlowShell.exe`. To build from the repository, run the following in PowerShell from the repository root. Close any running copy of the current build first.

```powershell
.\Build.ps1
.\build\FlowShell.exe
```

The build uses the Windows .NET Framework compiler and reads parameter metadata from the built-in Windows PowerShell Management and Utility modules. It needs no package downloads. The executable is unsigned.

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

- **Actions** includes 89 activities for desktop controls, variables, logic, files, CSV, JSON, tables, strings, dates, web requests and system tasks. Search by display name or PowerShell command. Use **Ctrl+F** to focus search.
- **Cmdlets** uses the parameter sets available at build time in Microsoft.PowerShell.Management and Microsoft.PowerShell.Utility. This build detected 190 cmdlets. These overlap with some actions. Select a parameter set before filling in values. Asterisks mark mandatory arguments. Empty optional fields are omitted. Some parameters require particular object types or a specific operating environment.
- In text fields, type plain text or use a variable such as `$result`. Start with `$$` for a literal dollar sign. Expression fields accept PowerShell directly. Cmdlet fields additionally accept `=expression` and `==` for a literal leading equals sign.
- **If**, **For each**, **Repeat**, **While** and **Try / catch** have drop zones. Dropping replaces the example body or appends to an existing body, as shown on each zone. Click the card to edit the branch as code. Drag an action onto the general canvas to add a separate step.
- A script can contain code outside the library. The editor recognizes supported statement forms and keeps other statements as code cards. Advanced named blocks and custom commands may stay in one card. Visual edits can normalize formatting. Keep a backup when editing existing scripts, especially signed ones.

## Desktop automation

Start the target app. Drag **Get text**, **Select list item** or another desktop action onto the workflow, then click **Pick element** in its form. Alternatively use the workflow's picker to suggest an action. Hover over the control, wait for the purple outline and press **F8**. Review the title, identifier, action and result variable. Use **Esc** to cancel. **Record** repeats this guided capture after each confirmed step. It does not log keystrokes or automatically execute the steps.

Desktop actions use Windows UI Automation. They require an interactive desktop, an open window with the specified title and one accessible match by automation ID or name. Select list items by their accessible text. Custom-drawn, virtualized and web controls may lack the required patterns. Password fields are excluded from text capture. The script includes UI helpers only when needed. Original FlowShell v1 files with their original runtime can be imported. Re-pick any steps that targeted the retired sample window.

## Running and testing

**Review code before running it.** Scripts run with your normal permissions. Defaults and literal fields are saved in plain text. Keep credentials and personal data out of shared scripts. A run uses a temporary snapshot in a separate Windows PowerShell process with no profile and no interactive prompts. Saved workflows run in their file directory. Unsaved workflows use the executable directory as the working directory and a temporary script path. **Stop** ends the runner. It cannot reverse earlier actions or stop independently launched apps.

Run `.\Test.ps1` after building. It opens a temporary test window, checks action and command parsing, and executes representative workflows for inputs, pipeline output, loops, data files and UI Automation. It writes diagnostic output and a preview under `.test`. It does not execute every native cmdlet or call a live web service.

The source lives under `src`. Add activity templates to `Activities.txt`, desktop helpers to `Runtime.ps1` and regression checks to `Tests.cs`. Root-level personal scripts, build outputs and test data are ignored by Git. Put reviewed examples under `examples`.
