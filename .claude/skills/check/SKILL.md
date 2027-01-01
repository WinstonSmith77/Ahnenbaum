---
name: check
description: Check all of Ahnenbaum thoroughly - read the code (bugs, data safety, tests, structure, texts, documentation), fix what is found, build, run the unit tests and the browser tests, and report the results and times. Use when the user types /check or asks to check, analyze or review everything.
---

Analyze the code and fix what you find. Take your time: being thorough matters more than being quick. Do not commit before the user agrees.
Area to look at: "$ARGUMENTS". If that is empty, cover everything.

1. Get an overview:
   - `git status -sb` and `git log --oneline -15`. Changes that are not committed yet belong to the user: keep them, and tell them apart from yours in the report.
   - Read `CLAUDE.md` and all files in `.claude/rules/`. They say what is intended: something described there is not a bug, but code that differs from it is a finding.
   - List all files with `git ls-files` and make a list of the areas below with their files. Tick off each file once it is read, so that none is left out.
2. Make sure that the code is sound before the first change: do "Build and test" below. A failure found here is the first finding.
   What already passed in this session for the same code is not repeated.
3. Read every file of each area completely, not only parts found by searching. For generated and foreign files (`Data/Migrations/*.Designer.cs`, the model snapshot, `wwwroot/leaflet`, `package-lock.json`) a glance is enough.
   - **Data** (`Data`, migrations, `DatabaseDescription.md`): loss of data, migrations of old files, dates, certainty, what `CleanCopy` forgets.
   - **Services**: people, marriages, names, groups, photos, undo, family graph, kinship, contradictions, missing places, map.
   - **Import, export, backup and restore**: does everything survive a round trip; damaged or foreign files; nothing outside the intended folders is written.
   - **Pages and components**: forms and their unsaved input, a refused or failed save, double clicks, two tabs at once, state kept too long, missing `await`, exceptions that end the circuit.
   - **JavaScript and CSS** (`wwwroot`): listeners that stay, the order of the handlers, keyboard, all styles, printing, narrow windows.
   - **Start, endpoints and desktop** (`Program.cs`, `Endpoints.cs`, `electron`, `.github/workflows`): what can be reached from outside, paths, headers, an app that is already running.
   - **Texts**: English, German and Danish mean the same and fit the place where they are shown; the three READMEs say the same, and it is true.
   - **Tests** (`tests`): do they check what their name says; would they fail without the code they are for; do they depend on time, language, order or speed; which important behavior has no test.
   - **Structure**: code that is there twice, is no longer used, stands in the wrong place or is hard to follow; classes that do too much; needless queries or work with many people.
   - **Documentation**: `CLAUDE.md`, the rules, the skills and the comments still match the code.
4. Check each suspicion before it counts: follow the code to the callers, or show it with a failing test or a small trial. Drop what cannot really happen.
   Use made-up data and a database of your own (`--Database:Path=…`, and `Backup:OneDrivePath` set to a test folder), never the real one.
5. Fix what is confirmed, the most serious first:
   - For each bug first a test that fails because of it, then the fix. Keep each change small and in the style of the code around it.
   - Clean up the structure only where it clearly helps, without changing the behavior.
   - Do not fix, but ask or suggest: what changes how the app is used, the format of stored data, a new dependency, a large rebuild, or a matter of taste.
   - Update the rules, `DatabaseDescription.md`, the texts in all languages and the READMEs where a fix makes that necessary.
6. When all fixes are in, do "Build and test" once more if the code changed since step 2. Find out why something fails, also if it only fails sometimes; do not just run it again.
   Then take the pictures of the READMEs again, also if nothing was fixed, as the look may have changed since the last time:
   `dotnet run --project tests/Ahnenbaum.BrowserTests --no-build -- pictures`. It names the files that changed. Compare each with the one before (`git show HEAD:docs/pictures/<file>`):
   keep it if the look of the app did change, and put the old one back (`git restore`) if no difference can be seen.
   Leave no test app or headless browser behind. If the app on port 5096 was running, restart it with the new code.
7. Report, the most important first:
   - What was fixed: what went wrong for the user, and where (`file:line`).
   - What was found but not fixed, and why, with a recommendation.
   - What is good as it is, in one or two sentences.
   - Which areas were covered, and honestly which were not or only briefly.
   - A table with step, result and time of the last "Build and test" and the total, with the numbers the script printed, the number of tests, and build warnings if there are any.
     For each failure that is left: the name of the test or the build error, the message, the place as `file:line`, and the likely cause in one sentence.
   - Which pictures of the READMEs changed.

   Then ask whether to commit and push.

## Build and test

Other skills do only this part. Run it from the repository root (it needs PowerShell 7, also on macOS) with a timeout of 600000 ms:

`pwsh -NoProfile -File .claude/skills/check/check.ps1`

It rebuilds everything (`--no-incremental`, so warnings are never hidden), then runs the unit tests in parts at the same time, together with the tests of the script of `/vs`, and after them the browser tests on their own (all skipped if the build fails), and measures each step.
Its exit code is the number of failed steps. The build must have no warnings.

If it says that the app on port 5096 was stopped, start it again as a background task, even after a failure:
`dotnet run --project src/Ahnenbaum.Web --launch-profile http --no-build`, with ` -- --razorHelper=false` at the end if it ran without `razorHelper` before. If it does not come up, say so.
