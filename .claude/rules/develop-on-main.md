# Develop on main

- Do all development directly on `main` in the normal checkout: no feature branches, no worktrees (not even temporary ones), no pull requests.
  Use a branch only if the user asks for one.
- Edit, build and test there, then ask once before committing and push to `origin main` on the go-ahead.
- `.claude/settings.json` lets background sessions edit the normal checkout (`"worktree": {"bgIsolation": "none"}`).
  If a session refuses such edits all the same, stop and tell the user; do not write around the guard with shell commands.
