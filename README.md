# ShellFlow — Visual PowerShell Script Creator

[**Open ShellFlow Web**](https://sudokg.github.io/ShellFlow/) · [**Download ShellFlow Desktop for Windows x64**](https://github.com/sudoKG/ShellFlow/releases/latest/download/ShellFlow-win-x64.zip) · [Release notes](https://github.com/sudoKG/ShellFlow/releases/latest)

ShellFlow is a **drag-and-drop PowerShell script builder**. Arrange actions, configure cmdlets and see the generated code as you work. Your workflow is a readable `.ps1` file you can edit in either version.

| | [ShellFlow Web](https://sudokg.github.io/ShellFlow/) | [ShellFlow Desktop](#start-shellflow-desktop) |
| --- | --- | --- |
| Get started | Open in a browser, no setup or account | Extract the portable Windows app |
| Build scripts | 200 activities, loops, conditions and parameters | Same visual workflow tools |
| Browse commands | Built-in catalog of 265 commands | Built-in catalog plus installed modules |
| Target apps and websites | Enter selectors manually | Pick live elements and record desktop actions |
| Run a workflow | Export the script to run locally | Run in the editor and inspect output |

**Try it in your browser.** [Launch ShellFlow Web](https://sudokg.github.io/ShellFlow/), choose **Templates → Branches** and drag a step into the loop. Choose **Export .ps1** to save it. You can open that file in ShellFlow Desktop to run it on Windows. [Web guide](web/README.md) · [Privacy](PRIVACY.md)

**ShellFlow Desktop** is the full Windows app, called ShellFlow Studio in the current release.

![ShellFlow's visual PowerShell editor showing a workflow that extracts an HTML table and creates an Excel report, alongside the generated script and output](Preview.png)

## What can you automate with PowerShell?

| Task | How to build it in ShellFlow |
| --- | --- |
| [Windows desktop automation](#desktop-automation) | Use the desktop recorder for robotic process automation (RPA). Record clicks, text entry and list selections, then edit and replay the steps. |
| [Browser automation and web scraping](#browser-automation) | Pick elements in Chrome or Edge, fill in forms, extract HTML tables and download files. |
| [Excel automation without Excel installed](#excel-file-waits-and-dialogs) | Create an `.xlsx` report, append rows, add formulas and format worksheets. |
| [File and folder reporting](examples/File%20report.ps1) | Start with the file report example, which lists and sorts files using `Get-ChildItem` and `Sort-Object`. Add **Export CSV** to save the results. |
| [REST API automation](#activity-library) | Send a request with `Invoke-RestMethod`, read JSON data and pass the results to another action. |
| [Reusable PowerShell scripts](#reusable-workflows) | Call another `.ps1` file, map parameters, pass pipeline input and capture output. |

## Start ShellFlow Desktop

ShellFlow Desktop runs on 64-bit Windows with Windows PowerShell 5.1 and .NET Framework 4.8.

1. Download the [portable ZIP with examples](https://github.com/sudoKG/ShellFlow/releases/latest/download/ShellFlow-win-x64.zip) and choose **Extract All** in File Explorer.
2. Open `ShellFlow.exe` in the extracted folder. No installer or build step is required.
3. Click **Example** to try the built-in workflow, or open `examples\SupplyReport.ps1` for the [browser-to-Excel demo](#try-the-supply-report).

If you only need the app, [download ShellFlow.exe](https://github.com/sudoKG/ShellFlow/releases/latest/download/ShellFlow.exe). The executable is unsigned. The [release notes](https://github.com/sudoKG/ShellFlow/releases/latest) include SHA-256 checksums for both downloads.

## Code signing policy

ShellFlow v1.0.0 is unsigned. We are preparing to apply for free code signing through the SignPath Foundation. See the [Code signing policy](CODE_SIGNING.md) for current signing status, maintainer roles and verification steps. The [privacy policy](PRIVACY.md) covers desktop recording, network access, local data and removal.

ShellFlow is available under the [MIT License](LICENSE).

## Build from source

For the browser editor, see the [ShellFlow Web build and deployment guide](web/README.md#development).

### Windows desktop build

Close any running copy of the current build first. Run these commands in PowerShell from the repository root.

```powershell
.\Build.ps1
.\build\ShellFlow.exe
```

The build uses the Windows .NET Framework compiler and reads command metadata from locally installed Windows modules under the Windows PowerShell installation directory. It needs no package downloads.

The [Windows build workflow](https://github.com/sudoKG/ShellFlow/actions/workflows/build.yml) compiles the app, checks its version and PowerShell examples, and verifies the portable package. To run the same checks after building, use Windows PowerShell 5.1 from a clean checkout.

```powershell
.\ci\Test-Build.ps1
.\ci\Package.ps1
```

The workflow uploads an unsigned executable separately from the portable ZIP and checksums. Official downloads are published through [GitHub Releases](https://github.com/sudoKG/ShellFlow/releases).

## Try the supply report

Open `examples\SupplyReport.ps1` after building, or use the portable package. Press **F5** and leave the defaults for Chrome, or enter Edge for Engine. The workflow extracts the table in [catalog.html](examples/catalog.html) in a temporary headless browser. [PriceRows.ps1](examples/PriceRows.ps1) calculates line totals with an optional discount (for example, 0.1 means 10%). The workflow saves a uniquely named workbook next to the script. With the defaults the three totals are 75, 38 and 64.

The build creates this standalone example from [SupplyReport.steps.txt](examples/SupplyReport.steps.txt) if the script is missing. It also refreshes an unchanged copy from the previous release. Keep both scripts and the HTML file together.

## Upgrading

Open your existing workflows directly in ShellFlow Studio. The editor recognizes the previous release's embedded helpers and uses the new name when you save. Your own script text is preserved. On first launch, ShellFlow copies existing module selections into `%LOCALAPPDATA%\ShellFlow` if no new catalog exists. The original catalog stays in place.

## Create your first PowerShell script

1. Click **Example** to load the name-cleaning workflow. Press **F5** and enter `Asha, Jo, Asha, Alex` for Names. Leave Separator blank to use its default. The output should contain Alex, Asha and Jo.
2. Click a workflow card to edit it, or drag an action from the left to insert it. The arrow on a card that assigns a variable inserts a **Write output** step for that variable. Use the other icons to duplicate or remove the step.
3. Use **Inputs** to add a parameter. Choose the type, optional default, and whether a value is required. ShellFlow generates a native `param(...)` block. The run dialog accepts one value per line for arrays. Changes made in this dialog apply only to that run.
4. Edit the PowerShell pane and press **Ctrl+Enter** to refresh the workflow. Click **Save .ps1** to choose a destination. **Copy** in the PowerShell pane includes any desktop helper functions.
5. Open the saved script in another editor or call it directly from PowerShell. No ShellFlow process is needed to run it.

## PowerShell parameters and pipelines

Use **Write output** or an ordinary PowerShell expression to return values. **Write message** prints to the host. **Display table** formats objects for display, so use it as a final presentation step. The Output pane shows the running process's text. Calling a saved script from PowerShell preserves pipeline objects.

```powershell
.\examples\Names.ps1 -Names 'Zoe|Jo|Zoe' -Separator '|'
$report = & '.\examples\File report.ps1' -Folder .\src -Filter '*.cs'
$report | Select-Object Name, Length
'green', 'blue' | .\examples\Pipeline.ps1 -Prefix Color -Uppercase
```

Press **Shift+F5** for the pipeline input box. Each line becomes one input string. **Read pipeline input** collects items in a variable. The visual parameter editor supports string, integer, double, switch, date/time and string array types. Edit more advanced declarations and validation attributes directly in the PowerShell pane.

## Activity library

To see how the PowerShell script generator handles loops and conditions, open [Branches.ps1](examples/Branches.ps1) in the visual workflow designer. Drag a **Write output** action into either branch of the `if/else` statement inside the `foreach` loop and watch where the new line appears in the script.

- **Actions** has 200 cards, including browser automation, reusable workflows, spreadsheet editing, file waits, prompts, window controls, text and date transformations, lists and dictionaries. Use **Ctrl+F** to search across names, PowerShell commands and field labels.
- **Commands** includes 265 commands on the test machine (234 cmdlets and 31 functions). Use the module filter or search for a parameter such as `DestinationPath`. The catalog includes the management and utility modules plus selected commands from Core, Archive, Diagnostics, Host, PrintManagement, International, ScheduledTasks, Storage, CimCmdlets, PnpDevice and BitsTransfer. Availability depends on installed modules at build and run time. Some commands overlap with the action cards. Choose a parameter set before entering values. Asterisks mark required parameters. Fields offer variables, enum names and validation choices when available. Empty optional parameters are omitted.
- In text fields, type plain text or use a variable such as `$result`. Start with `$$` for a literal dollar sign. Expression fields accept PowerShell directly. Cmdlet fields additionally accept `=expression` and `==` for a literal leading equals sign.
- **If**, **If / else**, **For each**, **Repeat**, **While** and **Try / catch** show their child actions as nested cards. Drag into an empty branch or between its cards. Edit, duplicate, reorder, send to output or remove child actions just like top-level actions. Moving the parent carries the whole block. The card count includes children. The visual editor expands up to 24 levels. More complex PowerShell such as `elseif` chains or typed catches can stay in a code card.
- A script can contain code outside the library. The editor recognizes supported statement forms and keeps other statements as code cards. Advanced named blocks and custom commands may stay in one card. Visual edits can normalize formatting. Keep a backup when editing existing scripts, especially signed ones.

## PowerShell cmdlet browser and installed modules

Open **Manage modules** to search the modules visible to Windows PowerShell 5.1. Hover over an entry for its path. The list shows the first available version per module name. Select only modules you trust. **Apply selection** imports the selected modules in a separate process, which can run their startup code. Studio caches command metadata and selections under `%LOCALAPPDATA%\ShellFlow`. It does not install modules.

Open **Commands** to search by module, cmdlet, function or parameter. Added commands use module-qualified names so different modules can offer the same command. Studio supports conventional verb-noun commands with named parameters and static parameter sets. Use a code card for aliases, dynamic parameters or complex pipelines. The script needs the module installed wherever it runs. After installing or updating modules, click **Refresh**, check the selection and apply again. Deselect modules to remove their extra cards. Existing scripts retain their PowerShell.

## Browser automation

1. Drag **Open browser** into the workflow and enter an HTTP(S) URL or local HTML file. Choose Chrome or Edge and Visible or Headless. Each session launches the installed browser in its own temporary profile. Relative HTML paths start at the saved script directory.
2. Use **Pick on page** inside a browser action to open a fresh preview of the URL. Shift-click a target, or press Esc to cancel. For **Extract HTML table**, select any cell in the desired table. The preview does not replay earlier steps. Enter a CSS selector manually for pages that require prior interaction.
3. Use **Wait for web element**, fill, click, select or check fields, then read values, attributes, page titles, text, links or tables. Most actions expect a single match. Table extraction uses the first row for headers. **Extract page links** returns Text and Url properties. Tabs are numbered from one in the browser's most-recent-first target list. **Download from page** clicks a download trigger and copies a single completed file to a new path.
4. Add **Close browser** when finished. Ordinary workflows also close remaining sessions at script exit. Forcibly stopping the process can leave a browser and temporary profile behind.

Browser cards use the top-level document and DOM events. They do not cross iframe or shadow-root boundaries. Some sites require native input or other handling. The desktop recorder remains separate. Browser automation requires local browser debugging to be allowed. Test against pages you control and avoid entering sensitive data in workflow fields.

## Reusable workflows

Save the parent and drag in **Run workflow**. Browse to a trusted `.ps1` and choose **Map inputs from script**. The mapper reads the parameter declarations without executing the file. Enter text, a variable like `$items`, or an expression like `=1 + 2`. You can edit the generated arguments hashtable directly. Use **Pipeline input** for objects sent through the pipeline and **Store in** for the child's success output.

A relative child path resolves beside its parent. Scripts in the same folder use a relative filename when selected through Browse. Keep children with their parent when sharing. Children run in the same PowerShell process in a new script scope. Errors can propagate to the parent's try/catch. Direct and indirect recursion are rejected and nesting is limited to 32 calls.

## Desktop automation

Start the target app. Drag **Get text**, **Select list item** or another desktop action onto the workflow, then click **Pick element** in its form. Alternatively use the workflow's picker to suggest an action. Hover over the control, wait for the purple outline and press **F8**. Review the title, identifier, action and result variable. Use **Esc** to cancel. The picker adds one step at a time.

### Record a sequence

1. Click **Record** and hover over a different application window. Press **F8 once** when the window is highlighted. Wait for the recorder toolbar.
2. Interact normally with the selected window. ShellFlow collects UI Automation events for supported clicks, text changes, list selections and checkbox changes. Consecutive edits in a single field become one **Set text** step. To add an explicit read, hover over supported text or a grid and press **F8** while recording.
3. Use **Pause** or turn off **Capture text** before entering private data. The recorder does not collect raw keystrokes. It skips password controls identified by Windows. Ordinary field values can contain sensitive information and will appear in the script. Apps can also emit events for changes made by their own code.
4. Click **Stop** or press **F9**. Uncheck unwanted actions and edit text values before choosing **Add to workflow**. Cancelling discards the recording. One Undo removes the whole batch. Replay begins only when you run the workflow.

Recording is scoped to one window. Separate popups, dynamic titles, controls without stable selectors and apps that do not expose Windows UI Automation events may require manual steps. Use **Pick element** for individual corrections. The toolbar shows the hotkeys that are available.

Desktop actions use Windows UI Automation. They require an interactive desktop, an open window with the specified title and one accessible match by automation ID or name. Select list items by their accessible text. Custom-drawn, virtualized and web controls may lack the required patterns. Password fields are excluded from text capture. The script includes UI helpers only when needed. Legacy v1 workflows with their original runtime can be imported. Re-pick any steps that targeted the retired sample window.

## Excel, file waits and dialogs

**Read Excel table** uses the first populated row as column headers. Leave the sheet name blank to read the first sheet. You can also list worksheet names and read a single cell such as `B3`. **Create Excel workbook** writes named object properties as columns to a new, single-sheet `.xlsx` file. It refuses to overwrite existing files. No Excel installation is required. These actions read cell values and cached formula results. They do not calculate formulas or reproduce workbook styles. Date-formatted numeric cells can appear as serial numbers. The reader limits individual XML parts to 32 MiB.

**Excel editing** works on existing `.xlsx` files. Add worksheets, write text or numbers, set or read formulas, write a table at a starting cell, append by matching object properties to unique headers in the first row, find the last stored row or clear a range. Style a range as Header, Bold, Currency, Percent, Date or Normal. Set a column width, freeze top rows or enable a filter. Use A1 addresses and ranges such as `A1:C4`. Formulas use Excel's stored syntax and recalculate when opened in a compatible spreadsheet application. Cached results can be missing or stale until then.

Close the workbook before editing. Each edit replaces the file after updating a temporary copy. Keep backups of important workbooks. Styling replaces the cell style and clearing removes cells including styles. Use simple worksheets without protected ranges or complex tables. Formatting is limited to 100,000 cells per step.

**Wait for file** and **Wait for file removal** check for presence or absence. A file can appear while a download is still in progress. **Dialogs** supports text and confirmation prompts, messages, folder selection and file selection. These require an interactive desktop. Helpers required by a workflow are embedded on save, so keep those regions intact when editing externally.

## Running and testing

**Review code before running it.** Scripts run with your normal permissions. Defaults and literal fields are saved in plain text. Keep credentials and personal data out of shared scripts. A run uses a temporary snapshot in a separate Windows PowerShell process with no profile and no console prompts. Saved workflows run in their file directory. Unsaved workflows use the executable directory as the working directory and a temporary script path. **Stop** ends the runner. It cannot reverse earlier actions or stop independently launched apps.

Run `.\Test.ps1` after building. It opens a temporary test window, checks action and command parsing, and exercises a local test module, child scripts, Excel edits, parameters, pipeline output, nested branches, tabular data, dialogs, file waits, recording, replay and UI Automation. Installed Chrome and Edge browsers run the local report headlessly. Browser tests are skipped if neither is available. Diagnostic output and previews go under `.test`. The suite does not execute every native cmdlet or call a live web service.

The source lives under `src`. Add activity templates to `Activities.txt`, desktop helpers to `Runtime.ps1` and regression checks to `Tests.cs`. Pass a `.ps1` file path as the only argument to the executable to open it without running it. Root-level personal scripts, build outputs and test data are ignored by Git. Put reviewed examples under `examples`.
