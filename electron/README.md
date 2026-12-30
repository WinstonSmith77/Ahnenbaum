# Desktop version with Electron (Windows x64 and macOS on Apple Silicon)

Shows Ahnenbaum in an Electron window. `main.js` starts the .NET program,
reads its address from the output and ends it with the window.

```
cd electron
npm ci
npm run package -- osx-arm64
npm run try
```

(or `/deploy-electron-osx-arm64` in Claude Code) makes `artifacts/electron/ahnenbaum-electron-<version>-osx-arm64.tar.gz` (on macOS only; needs Node.js 22.12 or newer and the .NET SDK)
and tries it out with a temporary database and an invisible window.
With `win-x64` (or `/deploy-electron-win-x64`) it is a `.zip` for Windows, which can be made on macOS too; `npm run try` only tries out the package for the computer it runs on.
The packages are not signed or notarized and use the database `~/Ahnenbaum/ahnenbaum.abdb`.
