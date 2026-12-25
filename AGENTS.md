# Agent rules

These rules apply to every coding agent in this repository (Cursor, Codex, Claude Code, and others). Follow them.

## Project

Ocarina Forge reads a dump the user already owns and writes a Godot 4.7 project. It does not run the game. Upstream Longshot is `MagicBeanDev/Longshot`.

### Layout

- `godot/Forge.Builder` — Windows and Linux desktop builder.
- `godot/Forge.Import` — dump readers. No Godot types.
- `godot/Forge.Project` — the plan that maps those readers onto `res://` paths.
- `godot/Forge.Cli` — `new`, `list-maps`, `models`, `reimport`, `check`, and `skin-check`.
- `godot/Forge.Import.Tests` and `godot/Forge.Project.Tests` — synthetic fixtures. They do not need a dump.
- `godot/viewer` — the Godot 4.7 .NET viewer.
- `godot/template` — the addon the generator copies into a project.
- `docs/formats/` — file formats, one page each. `docs/asset-pipeline.md` — dump to scene. `docs/features/` — one page a feature; `docs/features/commands.md` — generate and reimport. `docs/README.md` — every page of `docs/`.
- `build.sh` and `build.ps1` — restore, build, test, publish the launcher, and generate selected maps.

### Tests

```bash
./build.sh
```

On Windows, `build.ps1`. Godot 4.7 .NET and the .NET 8 SDK are the prerequisites. The importer tests do not launch Godot. The headless generate does, and it needs `GODOT` or `GODOT_BIN`.

Some tests of `Forge.Project.Tests` start Godot too.
Without `GODOT` or `GODOT_BIN` they are reported as skipped, so a green run without it has not run them.
To run them, name Godot, and set `REQUIRE_GODOT=1` so that a missing Godot fails instead:

```bash
GODOT=/path/to/godot REQUIRE_GODOT=1 dotnet test godot/Forge.Project.Tests/Forge.Project.Tests.csproj --nologo --filter "Area=Maps"
```

- Without `--filter` that is the whole suite, which takes minutes with Godot and seconds without.
- Each test class has one `[Trait("Area", "...")]`: Maps, Actors, Items, Quests, Dialogue, Cutscenes, Visuals, Blocks or Core. UI and Audio are kept for the first tests of those areas. Give a new class its area.
- Four Godot runs go at once on one computer, over every test run and worktree; the others wait. `FORGE_GODOT_RUNS` changes the number.
- A test that needs Godot is a `[GodotFact]` and starts it only through `GodotRun`, which gives each run its own settings folders and block library, a time limit and its place in that queue.
- A test deletes its temporary folder when it ends (`TempFolder`).
- `GoldenExportTests` compares whole exports with the results kept in `Forge.Project.Tests/GoldenExport/`. After a wanted change of an export, run it once with Godot and `FORGE_WRITE_GOLDEN=1`: that writes the results again (and fails on purpose), and the difference is read before it is committed.

## Git and PRs

- Never push to `main`. Push only to your own PR branch. Never force-push or rewrite pushed history. The owner verifies and merges every PR himself.
- Branch names must not start with a username prefix like `name/`. Use a plain descriptive name (for example `godot-project-gen`).
- In the PR body, use `Closes #N` only when the PR fully resolves an issue. Use `Refs #N` when it only partly covers one.
- When picking up an issue, add the `in-progress` label. The GitHub update replaces the whole label set, so keep the existing labels. Remove `in-progress` when the PR merges or work stops.
- Never push to upstream Longshot (`MagicBeanDev/Longshot`).

## Research and docs

- Before reverse-engineering any game or engine behavior or file format (lighting, actors, formats, collision, behavior), consult Longshot's modding API and its docs first: the module list via `has()`, the type definitions, and the spec. Also check this repo's `docs/formats/`.
- Document everything new learned about the game or its file formats on the format's page under `docs/formats/`. Nothing should need to be rediscovered.
- Keep docs up to date with every change: plans, how-to-run, and architecture docs.
- A feature's docs go on its own page under `docs/features/`. New findings about a file format go on its page under `docs/formats/`.
- Write one sentence a line in those pages, so that two branches editing one paragraph merge.
- `docs/formats.md` and `docs/godot-project.md` are indexes and get no new content.

## Blocks

- **Whenever a change adds or widens what Blocks can do** (a value, an item, an event's field, an action, or something Longshot now tells or takes), go through every other block before it is done and bring the ones it makes out of date up to date: the names and items its lists offer, its conditions, actions and log holes, function inputs, damage rules, load-time changes, tooltips, notes, limits and the docs. If a block can now offer the thing itself (Link's Master Sword) where it had a stand-in (`smallWeapon`), offer the thing, and keep what older projects saved working.
- Say in the summary what was checked and what was brought up to date. Where a list mirrors one of Longshot's or another block's, a test compares the two (`TheRealBuildersTypesAgreeWithTheBlocks`, `WhatAHitWasDealtWithCanBeAnItem`), so that the next change cannot leave it behind.

## Legal and assets

- Never commit Nintendo trademarks or game assets. Never commit baked, imported, generated, or cached output. Everything is read from the user's own game dump at runtime.
- Keep the credits for Hyblitze, Zirem, NupExplorer (lunixxx37), KaboWabo/Kabosune, and BfresLibrary (KillzXGaming/Syroot). Add any new third-party library with its license. NuxsGit is a reference only, so never copy its code. Never use HookyMod code.

## Testing and claims

- Never launch the actual game. Do not kill or restart the owner's running server or game processes. Tell the owner to.
- Never claim compatibility (specific GPUs such as AMD, Linux, Steam Deck, and others) without verifying it. Say clearly what was run and what is untested. The GitHub workflow on `ubuntu-latest` is a Linux run of the tests and the headless generate. It is not a Steam Deck run and it is not the owner's GPU.
- Do not disturb a dirty working tree or uncommitted changes that are not yours.
- Do not post anything externally (issues, comments, messages) unless asked.
