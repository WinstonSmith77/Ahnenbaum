---
name: shell
description: Open a terminal window in the project folder of Ahnenbaum, or in a folder of it, on macOS or Windows. Use when the user types /shell or asks to open a shell, terminal or console in the project.
argument-hint: "[folder]"
---

Open a new terminal window for the user. Do not change any files and do not run anything else in that window.
Folder: "$ARGUMENTS" (empty: the repository root).

1. Take the full path of the folder, relative ones from the repository root. A name that is not a path ("the tests", "electron"): find the folder meant.
   If a file is named, take its folder. If there is no such folder, say so and open nothing.
2. Check the system (the platform in your environment; if unsure, `uname -s`: `Darwin` is macOS), then open the window.
   - Windows, with the PowerShell tool: Windows Terminal if there is one, else a window of PowerShell.

     `if (Get-Command wt -ErrorAction SilentlyContinue) { wt -d "<folder>" } else { Start-Process pwsh -WorkingDirectory "<folder>" }`

   - macOS, with the Bash tool: `open -a Terminal "<folder>"`
   - Another system: say that it is not supported, and give the folder to `cd` into.
3. Report in one sentence which folder was opened, or the error if the command failed.
