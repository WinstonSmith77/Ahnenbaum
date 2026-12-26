---
name: deploy
description: Create the standalone (self-contained) versions of Ahnenbaum for Windows x64 and macOS on Apple Silicon, which run without .NET installed, as archives in artifacts/deploy. Use when the user types /deploy or asks for a standalone, self-contained or release version.
---

Create the standalone packages. Only build and report; do not change any code, commit, upload or publish anything.

1. Run this from the repository root with the PowerShell or the Bash tool (it needs PowerShell 7, also on macOS) and a timeout of 600000 ms:

   `pwsh -NoProfile -File .claude/skills/deploy/deploy.ps1`

   It publishes the desktop version (`-p:DesktopApp=true`) for `win-x64` and `osx-arm64` and packs it, then unpacks the package that fits this computer
   and starts it with a temporary database and an invisible browser window, to see that its page is served and that closing the window ends it.
   A running app and the real database are not touched. Its exit code is the number of failed steps.
2. Report briefly:
   - Both archives with full path and size, and the version. Say so if the script warns about uncommitted changes.
   - Which package was tried out; the other one was only built, so say that it is untested.
   - For a failure: the error, the place as `file:line` if there is one, and the likely cause in one sentence. Offer to fix it, but wait for the answer.
3. Tell how to start it on the other computer:
   - Windows: unpack the zip, double-click `Ahnenbaum.exe`. SmartScreen may warn, as the app is not signed: "More info" → "Run anyway".
   - macOS: unpack the `.tar.gz`, move `Ahnenbaum.app` to Applications, once in the Terminal `xattr -dr com.apple.quarantine /Applications/Ahnenbaum.app`
     (the app is not notarized), then double-click it.
   - It opens in a window of its own, shown by Edge or Chrome (without them in a tab of the default browser); closing the window ends it.
   - The packages hold no family data: the app uses `~/ahnenbaum/ahnenbaum.abdb` on that computer. Data moves with "Database backup" and "Restore database".
