---
name: check
description: Build Ahnenbaum, run the unit tests and the browser tests, and report failures and the time each step took. Use when the user types /check or asks to check everything.
---

Check the current state of the project. Only report; do not change any code.

1. Run this from the repository root with the PowerShell or the Bash tool (it needs PowerShell 7, also on macOS) and a timeout of 600000 ms:

   `pwsh -NoProfile -File .claude/skills/check/check.ps1`

   It rebuilds everything (`--no-incremental`, so warnings are never hidden), then runs the unit tests, the browser tests and the tests of the script of `/vs` (all skipped if the build fails), and measures each step.
   Its exit code is the number of failed steps.
2. If it says that the app on port 5096 was stopped, start it again as a background task, even after a failure:
   `dotnet run --project src/Ahnenbaum.Web --launch-profile http --no-build`
   If it does not come up, say so.
3. Report briefly:
   - A table with step, result and time, and the total time, with the numbers the script printed.
   - The number of tests, and the build warnings if there are any (the project should have none).
   - For each failure: the name of the test or the build error, the message, the place as `file:line`, and the likely cause in one sentence.
     Read the code concerned if needed to name the cause.
4. If something failed, offer to fix it, but wait for the answer.
