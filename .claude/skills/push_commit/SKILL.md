---
name: push_commit
description: Commit all changes of Ahnenbaum on main and push them to origin. Runs only when the user types /push_commit.
argument-hint: "[commit message]"
disable-model-invocation: true
---

Commit all changes and push them to `origin main`. Typing this command is the go-ahead for both: do not ask again, except where a step says so.
Run git as plain commands, one per call (see `CLAUDE.md`).

1. Look at what would be committed: `git status`, `git diff HEAD`, and read new files, which the diff does not show.
   - Nothing changed: push commits that are not on `origin` yet (`git status -sb` shows "ahead"), or say that there is nothing to do. Then stop.
   - Not on `main`: say so and ask.
   - Real family data, databases (`.abdb`, `.db`), exports, backups or secrets among the changes: do not commit, name the files and ask.
   - Changes that were not made in this session: commit them too, but name them in the report.
2. The tests that the changes affect must have passed for the code as it is now, in a build without warnings. Run only what is missing; what already passed in this session for the same code is not repeated.
   Do not build if the code as it is now was already built in this session without warnings: skip each `dotnet build` below, and take the unit tests and browser tests with `--no-build` instead of "Build and test", which rebuilds everything.
   - `src`, or a build file (`*.props`, `*.csproj`, `*.slnx`, `.editorconfig`): unit tests and browser tests. If neither has run yet, do "Build and test" of `.claude/skills/check/SKILL.md`, without the rest of that skill.
   - only `tests/Ahnenbaum.Tests`: `dotnet build`, then `dotnet test --no-build`.
   - only `tests/Ahnenbaum.BrowserTests`: `dotnet build`, then `dotnet run --project tests/Ahnenbaum.BrowserTests --no-build`.
   - `.claude/skills/vs/*.ps1`: `pwsh -NoProfile -File .claude/skills/vs/vs.tests.ps1`.
   - `electron`: `node --check` for the changed scripts; the release workflow tries out the packages.
   - only `DatabaseDescription.md`: as for `tests/Ahnenbaum.Tests`, which compares it with the database.
   - only other texts (`*.md`) or the workflow: nothing.

   Do not commit if a step fails or the build has warnings: report it and offer to fix it.
   Do not take the pictures of the READMEs here: `/check` does that.
3. `git add -A`, then `git commit`. The message is the argument if one was given: "$ARGUMENTS". Otherwise write one in English like those in `git log --oneline -5`:
   one line that says what changes for the user, with a second paragraph (`-m` again) only if needed. Add the usual attribution line at the end.
4. `git push`. If it is refused because `origin` has newer commits: `git pull --rebase`, then push again. On a conflict stop, name the files and ask. Never force a push.
5. Check with `git status -sb` that `main` matches `origin/main`.
6. Do not build or restart the app only for the new version number: it shows it after the next build. Restart it only if it was started in this session and does not run the committed code yet,
   with `--no-build` if that code is built already.
7. Report briefly: the commit (short hash and message), what it contains, the result of the check or why there was none, and whether the app was restarted.
