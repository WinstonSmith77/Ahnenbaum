---
name: start
description: Start Ahnenbaum directly as a .NET server (without Electron) at http://localhost:5096 and open it in the default browser. Use when the user types /start or asks to start, run or open the app. With the names of the elements at the mouse (razorHelper) use start_helper instead.
---

Start the app from the source code and open it in the browser. Do not change any code. It works with the real database, `~/Ahnenbaum/ahnenbaum.abdb`.

1. Look whether it runs already: `curl -s -o /dev/null -w "%{http_code}" http://localhost:5096`
   - 200: look whether it runs with `razorHelper`: then `curl -s http://localhost:5096` has `class="razor-helper"` in it.
     If not, go on with step 4; it may be an older build, so say that it was running already.
     If it does, and it was started in this session, stop it as in step 5 and go on with step 2. If it was started elsewhere, say so and ask before stopping it.
   - Another answer: something else uses the port. Say so and stop.
   - No answer (000): go on.
2. Look whether the desktop version is running (macOS: `pgrep -fl 'Ahnenbaum.app/Contents/MacOS'`, Windows: `Get-Process Ahnenbaum -ErrorAction SilentlyContinue`).
   Both would work on the same database, and undo in one does not know the changes of the other: ask the user to close it first.
3. Start the server from the repository root as a background task:

   `dotnet run --project src/Ahnenbaum.Web --launch-profile http -c Release -- --razorHelper=false`

   The launch profile turns `razorHelper` on, which hides the hover texts; the argument turns it off again.

   Release has an output folder of its own, so the running app does not block the Debug builds and tests.

   Wait until http://localhost:5096 answers with 200, at most 90 seconds (it is built first). If the task ends or does not answer in time,
   report the error from its output with the likely cause, and do not open the browser.
4. Open the page: macOS `open http://localhost:5096`, Windows `Start-Process http://localhost:5096`.
5. Report in one or two sentences: the address, that closing the browser tab does not end the server, and that it runs until it is stopped here or this session ends.
   If the user asks to stop it, stop the task started here. The server is a process of its own (`Ahnenbaum.Web`) and may outlive it: if the port still answers,
   also end the process that listens on 5096 (macOS: `lsof -nP -iTCP:5096 -sTCP:LISTEN`), after checking that it is the one from this folder.
