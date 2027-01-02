---
paths:
  - "electron/**"
  - ".github/workflows/**"
  - ".claude/skills/deploy*/**"
  - "src/Ahnenbaum.Web/Services/Desktop*.cs"
  - "src/Ahnenbaum.Web/Program.cs"
  - "src/Ahnenbaum.Web/icon.*"
  - "tests/Ahnenbaum.Tests/DesktopAppTests.cs"
---

# Desktop version (Electron)

- Desktop version: `electron/` (see its README) shows the app in an Electron window, for Windows x64 and macOS on Apple Silicon, without .NET installed.
  `/deploy-electron-osx-arm64` and `/deploy-electron-win-x64` pack it into `artifacts/electron` (`package.mjs`, systems in `targets.mjs`) and try it out (`try.mjs`), if it fits this computer.
  `/deploy` does all of these that work on this computer (the macOS package needs a Mac); a new `deploy-*` skill belongs to it by itself.
  On GitHub the workflow `.github/workflows/release.yml` (started by hand under Actions) runs all tests, does the same on Windows and macOS and puts both packages into a draft release, or a published one with its checkbox.
  The build property `DesktopApp` sets the switch `Ahnenbaum.Desktop` (`DesktopApp.IsEnabled`); without it nothing of this runs in the .NET program.
  `electron/main.js` starts that program. `Services/DesktopApp.cs` listens on a free port of 127.0.0.1, prints the address (`TellAddress`) and ends when its standard input does, that is with Electron.
  The guides (`docs/*.pdf`) lie next to that program; `main.js` opens the right one in the program for PDF files when the button "Help" asks for a window with its address, such as `/Guide.pdf`.
  `Services/DesktopFolder.cs`: `error.txt`, `running.lock` (locked by the running app; a second start only passes on its address) and `running.txt` (its address) in the folder for local app data;
  the browser data of Electron is in `electron` there. Setting for tests: `Desktop:Folder`. The icon is drawn in `icon.svg`; `icon.ico`, `icon.icns` and `wwwroot/icon.png` are made from it.
