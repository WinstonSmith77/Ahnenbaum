---
name: deploy-electron-win-x64
description: Create the desktop version (Electron) of Ahnenbaum for Windows x64, which needs neither .NET nor Edge or Chrome, as a .zip archive in artifacts/electron. Use when the user types /deploy-electron-win-x64 or asks for a desktop, standalone or Electron package for Windows.
---

Create the Electron package for Windows. Only build and report; do not change any code, commit, upload or publish anything.

1. It works on Windows and macOS, with Node.js 22.12 or newer and the .NET SDK. The last Windows package in `artifacts/electron` is replaced:
   on Windows, if an `Ahnenbaum.exe` is running from there, ask the user to close it first.
2. Run this from the repository root with a timeout of 600000 ms:

   `npm --prefix electron ci && npm --prefix electron run package -- win-x64`

   Only on Windows x64 also `npm --prefix electron run try`: it unpacks the archive and starts it with a temporary database and an invisible window.
   The real database is not touched. Any failure gives an exit code other than 0.
3. Report briefly:
   - The archive with full path, size and version. Say so if the script warns about uncommitted changes.
   - On Windows that it was tried out (saving, printing and choosing files in the real dialogs is not part of that); elsewhere that it is only built and untested.
   - For a failure: the error, the place as `file:line` if there is one, and the likely cause in one sentence. Offer to fix it, but wait for the answer.
4. Tell how to start it on Windows: unpack the whole zip, double-click `Ahnenbaum.exe` in the folder `Ahnenbaum`. SmartScreen may warn, as the app is not signed: "More info" → "Run anyway".
   The package holds no family data: the app uses `~/ahnenbaum/ahnenbaum.abdb` on that computer.
