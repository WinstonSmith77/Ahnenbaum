---
name: deploy-electron-osx-arm64
description: Create the Electron version (prototype) of Ahnenbaum for macOS on Apple Silicon, which needs neither .NET nor Chrome or Edge, as a .tar.gz archive in artifacts/electron, and try it out. Use when the user types /deploy-electron-osx-arm64 or asks for an Electron package; for the version that uses Chrome or Edge use deploy.
---

Create the Electron package. Only build and report; do not change any code, commit, upload or publish anything.

1. It works only on macOS on Apple Silicon, with Node.js 22.12 or newer and the .NET SDK. `artifacts/electron` is replaced:
   if `pgrep -fl 'artifacts/electron/.*Ahnenbaum.app'` shows an app running from there, ask the user to close it first.
2. Run this from the repository root with a timeout of 600000 ms:

   `npm --prefix electron ci && npm --prefix electron run package && npm --prefix electron run try`

   `package` publishes the .NET program, packs it with Electron and signs it without a certificate. `try` unpacks the archive and starts it
   with a temporary database and an invisible window. The real database is not touched. Any failure gives an exit code other than 0.
3. Report briefly:
   - The archive with full path, size and version. Say so if the script warns about uncommitted changes.
   - That it was tried out, and that saving, printing and choosing files in the real dialogs is not part of that.
   - For a failure: the error, the place as `file:line` if there is one, and the likely cause in one sentence. Offer to fix it, but wait for the answer.
4. Tell how to start it on a Mac: unpack the `.tar.gz`, move `Ahnenbaum.app` to Applications (it replaces the version of `/deploy`, which has the same name),
   once in the Terminal `xattr -dr com.apple.quarantine /Applications/Ahnenbaum.app` (the app is not notarized), then double-click it.
   The package holds no family data: the app uses `~/ahnenbaum/ahnenbaum.abdb` on that computer, like the other version.
