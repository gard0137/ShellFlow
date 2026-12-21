# ShellFlow privacy policy

Updated December 20, 2026

## ShellFlow Web

[ShellFlow Web](https://sudokg.github.io/ShellFlow/) loads from GitHub Pages. GitHub receives the page request under its [privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement). Once loaded, the editor processes scripts in your browser. It does not upload your workflows, execute PowerShell, record desktop activity or scan installed modules.

By default, autosave stores your current script and unapplied edits in plain text in this browser profile. Other pages on the same origin can share browser storage. Avoid putting secrets in scripts. Choose the file name menu → **Turn off autosave** to remove the saved draft and stop saving future edits. Clearing site data also removes preferences. Exported scripts remain in your downloads until you remove them.

## ShellFlow Desktop

ShellFlow Studio is a Windows desktop application. It has no ShellFlow account, analytics service, automatic update check or crash reporting service. ShellFlow does not send your workflows, recordings, inputs or output to the maintainer. The actions you choose, scripts you run and modules you import can access files, change your system and send data using your Windows permissions.

## What stays on your computer

- **Workflows.** You choose where to save readable PowerShell files. Literal values, defaults, paths, selectors and captured text can be stored in plain text. Files saved in a shared or synchronized folder follow that folder's sharing rules.
- **Desktop recording.** After you select a window, the recorder observes supported Windows UI Automation events in that window. It can capture window titles, control names, identifiers, text and selections. It skips controls marked as passwords. Other fields may contain sensitive information. Pause recording or disable text capture before entering private data. Review the recorded steps before saving.
- **Runs and output.** Studio sends run inputs to a local PowerShell process. It writes a temporary script alongside a saved workflow or in the Windows temporary folder. Output appears in the editor. Copy commands place data on the Windows clipboard. Scripts, other applications and system logging may independently retain data.
- **Modules.** Applying module selections imports the selected modules in a separate PowerShell process. Imports can run module code. The local catalog in `%LOCALAPPDATA%\ShellFlow\catalog.txt` contains module paths, selections and command metadata. An upgrade can copy an existing catalog from the earlier application folder.
- **Temporary data.** Module scans, browser picking and workflow runs can use temporary files. ShellFlow attempts to remove them when the operation finishes. Crashes and forced stops can leave files or browser profiles behind.

## Network access and third parties

ShellFlow makes network requests for operations you initiate, such as opening a URL, downloading a file, calling an API or accessing a network path. Review destinations and the data sent by your workflow, including child scripts and imported modules.

Browser actions and the page picker start Chrome or Edge in a temporary profile. ShellFlow communicates with that browser over a local loopback connection. The browser may contact its own services, sites you visit and third parties those sites load. Websites receive the data you submit. Browser and operating system settings also apply.

- [Google privacy policy for Chrome and Google services](https://policies.google.com/privacy)
- [Microsoft privacy statement for Windows and Edge](https://www.microsoft.com/privacy/privacystatement)
- [GitHub privacy statement for downloads, issue reports and project hosting](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement)

The proposed signing process would send the project's compiled executable and build information to [SignPath](https://signpath.io/privacy-policy). Signing happens during release preparation. Running ShellFlow does not send user workflows to SignPath.

## Removal and contact

Close ShellFlow and any browser sessions it launched. The app is portable. Back up any files you want to keep, then delete the executable or extracted package folder. To remove the local module cache, delete `%LOCALAPPDATA%\ShellFlow\catalog.txt`. If you upgraded, you can also remove the previous catalog in `%LOCALAPPDATA%\FlowShell` if you no longer use the old version. Saved workflows, reports, downloads and changes made by your scripts remain until you remove or reverse them.

For questions, contact [@sudoKG](https://github.com/sudoKG) through the [project](https://github.com/sudoKG/ShellFlow/issues). GitHub issues are public. Do not include secrets, personal data or unredacted recordings.
