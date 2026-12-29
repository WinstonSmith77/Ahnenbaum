---
name: update-packages
description: Update the NuGet packages, the .NET tools and the Node packages (Electron) of Ahnenbaum to their newest stable versions, then check that everything still works. Use when the user types /update-packages or asks to update the packages or dependencies.
---

Update the packages directly named in the project files. Do not commit before the user agrees.

1. See what is outdated, from the repository root:
   - `dotnet restore`, then `dotnet list package --outdated`, `dotnet list package --vulnerable --include-transitive` and `dotnet list package --deprecated`
   - `dotnet tool search dotnet-ef` (the version in use is in `dotnet-tools.json`)
   - `npm --prefix electron ci`, then `npm --prefix electron outdated` (exit code 1 only means that something is outdated) and `npm --prefix electron audit`

   If nothing is outdated, report that and stop.
2. Update to the newest stable versions, no previews:
   - NuGet: change `Version="…"` in the `.csproj` files. All `Microsoft.EntityFrameworkCore.*` packages and the tool `dotnet-ef` always get the same version (`dotnet tool update dotnet-ef --version <version>`).
   - Node: `npm --prefix electron install --save-dev --save-exact <package>@latest` for each outdated one, then `npm --prefix electron update` for the indirect ones.
   - Leave alone: indirect NuGet packages (the direct ones choose them; only with a known security problem suggest an own reference), the target framework and the .NET SDK,
     and the move to a successor with another name (e.g. `xunit` → `xunit.v3`). Mention these instead.
   - For a new major version read its release notes for breaking changes that concern this project.
3. Check:
   - Do "Build and test" of the skill `check` (`.claude/skills/check/SKILL.md`), without the rest of that skill: build without warnings, unit tests, browser tests.
     If new analyzers bring warnings, fix them or ask; do not just switch the rule off.
   - After an update of Entity Framework also `dotnet ef migrations has-pending-model-changes --project src/Ahnenbaum.Web` (`dotnet tool restore` first): there must be none.
   - After an update of a Node package, or of a NuGet package of `Ahnenbaum.Web`, on macOS on Apple Silicon also
     `npm --prefix electron run package -- osx-arm64 && npm --prefix electron run try`. The Windows package can only be tried out on Windows; say so.

   If an update breaks something that is not quickly fixed, take back that one package and report why.
4. Report briefly: a table with package, old and new version and what it is for; what was already the newest; security problems; what was left alone and why; the results of the checks.
   Then ask whether to commit and push.
