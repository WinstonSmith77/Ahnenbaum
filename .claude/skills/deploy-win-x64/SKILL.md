---
name: deploy-win-x64
description: Create the standalone (self-contained) version of Ahnenbaum for Windows x64 only, as a .zip archive in artifacts/deploy. Use when the user types /deploy-win-x64 or asks for a standalone version for Windows only; for all systems use deploy.
---

Create the standalone package for Windows x64. Follow `.claude/skills/deploy/SKILL.md` (read it first), with these differences:

- Run the script with the system: `pwsh -NoProfile -File .claude/skills/deploy/deploy.ps1 -Rid win-x64`
- There is only this one archive to report; one for the other system from an earlier run stays in `artifacts/deploy`.
  It is tried out only on Windows x64; if the script says "Not tried out", say that it is untested.
- Tell only how to start it on Windows.
