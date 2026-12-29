---
name: vs
description: Open the project folder of Ahnenbaum in Visual Studio Code, optionally with a certain file or line, always in the same window. Use when the user types /vs or asks to open the project, a file or a place in the code in VS Code.
argument-hint: "[file, file:line, class or description]"
---

Open this repository in Visual Studio Code. Do not change any files.
What to open besides the folder: "$ARGUMENTS" (empty: only the folder).

1. Run the script from the repository root, with the item in quotes (without one for only the folder):

   `pwsh -NoProfile -File .claude/skills/vs/vs.ps1 "<item>"`

   It takes a path or (part of) a file name, also with `:line` or `:line:column`, and finds the file itself.
   For a description ("the undo code", "the German texts") or a place in a file, look up file and line first and pass these.
   "It" or "that file" means the one last talked about.
2. Exit code 2, several files fit: if the conversation makes clear which one is meant, run it again with that path, else ask.
   Exit code 1: nothing was opened. If no file was found, search for what may be meant; if there is nothing, say so and open only the folder.
3. Report in one sentence what was opened. VS Code now has the keyboard focus: what is typed next lands in the opened file, not in this chat.

The script always passes the folder, by which VS Code finds the window of this project again, so nothing has to be remembered.
Do not call `code` with `--new-window`, `--reuse-window` (it would replace the folder of another project's window) or `--add`.
