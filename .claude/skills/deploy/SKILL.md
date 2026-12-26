---
name: deploy
description: Create the desktop packages of Ahnenbaum for all systems that can be built on this computer, by doing all the other deploy skills (deploy-electron-win-x64, deploy-electron-osx-arm64). Use when the user types /deploy or asks for all packages, or for a desktop package without naming a system.
---

Create all packages. Only build and report; do not change any code, commit, upload or publish anything.

1. Read every other deploy skill, `.claude/skills/deploy-*/SKILL.md`: each describes the package for one system, with its conditions, commands, report and how to start it.
   A new one belongs to this command by itself.
2. Check the conditions of each. Leave out a package that cannot be made on this computer (the macOS one needs a Mac); do not try it.
   If an app must be closed first, ask the user before starting anything.
3. Do the others one after the other, not at the same time: they share the build folders of the .NET project.
   - `npm --prefix electron ci` only once, before the first.
   - `npm --prefix electron run try` only once, after the package for this computer.
   - If one fails, still do the rest.
   - If `npm` is not found on Windows although `C:\Program Files\nodejs` exists, put that folder in front of the `Path` of the command.
4. Report all in one: a table with system, result (tried out, only built, failed, left out), and the archive with full path and size; the version once.
   Then what the single skills ask for: a warning about uncommitted changes, the cause of each failure, how to start each package that was made.
   Name what was left out and why. An older archive of it may still lie in `artifacts/electron`: say so, with its version, so that it is not taken for a new one.
   All packages at once are only made by the workflow `Release` on GitHub (Actions > Release > Run workflow). Mention it if one was left out, but do not start it.
