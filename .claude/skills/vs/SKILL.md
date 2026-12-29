---
name: vs
description: Open the project folder of Ahnenbaum in Visual Studio Code, optionally with a certain file or line, always in the same window. Use when the user types /vs or asks to open the project, a file or a place in the code in VS Code.
argument-hint: "[file, file:line, class or description]"
---

Open this repository in Visual Studio Code. Do not change any files.
What to open besides the folder: "$ARGUMENTS" (empty: only the folder).

1. Find the item, if one was given:
   - A path, also with `:line` or `:line:column`: take it, relative to the repository root. It may be outside the repository too.
   - A name or description (`PersonEdit`, "the undo code", "the German texts"): find the file, and the line if a certain place is meant.
     Several that fit equally well: ask which one. "It" or "that file" means the one last talked about.
   - Nothing found: say so, and open only the folder.
   - A folder inside the repository: VS Code would open it in a window of its own. Open its most fitting file instead, and say so.
2. Run one command, with absolute paths in quotes:
   - only the folder: `code "<root>"`
   - with an item: `code "<root>" --goto "<file>:<line>"` (without `:<line>` if no line is meant)

   Always give the folder, also for a single file: VS Code knows its windows by their folder, so this brings the window of this project to the front,
   also after a restart, or opens it if there is none. Nothing has to be remembered. Without the folder the file would land in whichever window was used last.
   Never use `--new-window`, `--reuse-window` (it would replace the folder of another project's window) or `--add`.
3. If `code` is not found: on macOS use `"/Applications/Visual Studio Code.app/Contents/Resources/app/bin/code"`,
   on Windows `& "$env:LOCALAPPDATA\Programs\Microsoft VS Code\bin\code.cmd"`. If that is missing too, say that VS Code is not installed.
4. Report in one sentence what was opened.
