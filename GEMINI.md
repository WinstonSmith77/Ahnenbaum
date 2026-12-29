# Ahnenbaum

Instructions for the AI tools of Google (Gemini CLI, Antigravity and others). They are the same as for Claude Code and stay in its files, so that they are kept in one place:
change them there, not here. If your tool does not load the two files below by itself, read them completely before doing anything else.

@./CLAUDE.md

@./.claude/rules/develop-on-main.md

## What Claude Code does by itself

- The other files in `.claude/rules/` belong to certain areas; the `paths` at the top of each say which. Read the matching one before planning or changing something there.
- The commands like `/check`, `/push_commit` and `/start` are in `.claude/skills/<name>/SKILL.md`. If the user types or asks for one, read that file and follow its steps.
- Commit and push only after the user agreed. Name yourself, not Claude, if you add a line about the author to a commit message.

## Real family data

The real database and photos are in `~/ahnenbaum`, outside this repository. Do not read, change or send anything from there unless the user asks for it.
For trying something out, start the app with a database of its own (`--Database:Path=…`) and `Backup:OneDrivePath` set to a test folder.
