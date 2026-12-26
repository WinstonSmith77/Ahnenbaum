# Electron prototype (macOS on Apple Silicon)

Shows the standalone Ahnenbaum in an Electron window instead of one of Edge or Chrome. `main.js` starts the .NET program
with `--Desktop:Shell=true`, reads its address from the output and ends it with the window.

```
cd electron
npm ci
npm run package
npm run try
```

(or `/deploy-electron-osx-arm64` in Claude Code) makes `artifacts/electron/ahnenbaum-electron-<version>-osx-arm64.tar.gz` (needs Node.js 22.12 or newer and the .NET SDK)
and tries it out with a temporary database and an invisible window.
Like the package of `/deploy` it is not notarized and uses the database `~/ahnenbaum/ahnenbaum.abdb`.
