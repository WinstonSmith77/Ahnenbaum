---
name: deploy-osx-arm64
description: Create the standalone (self-contained) version of Ahnenbaum for macOS on Apple Silicon only, as a .tar.gz archive in artifacts/deploy. Use when the user types /deploy-osx-arm64 or asks for a standalone version for macOS only; for all systems use deploy.
---

Create the standalone package for macOS on Apple Silicon. Follow `.claude/skills/deploy/SKILL.md` (read it first), with these differences:

- Run the script with the system: `pwsh -NoProfile -File .claude/skills/deploy/deploy.ps1 -Rid osx-arm64`
- There is only this one archive to report; one for the other system from an earlier run stays in `artifacts/deploy`.
  It is tried out only on macOS on Apple Silicon; if the script says "Not tried out", say that it is untested.
- Tell only how to start it on macOS.
