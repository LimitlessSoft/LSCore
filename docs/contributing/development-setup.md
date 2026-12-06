# Development Setup

What you need installed to work on LSCore, how to get a first build, and how day-to-day work is
isolated in git worktrees.

## Prerequisites

- **.NET 10.0 SDK** -- all projects target `net10.0`.
- **CSharpier 1.3.0** as a global dotnet tool
  (`dotnet tool install --global csharpier --version 1.3.0`) -- the version CI pins. See
  [Conventions](conventions.md#csharpier).
- **Node.js** and **npm** -- for the version-upgrade tool in `tools/version-upgrade/` (see
  [Versioning](../releasing/versioning.md#version-upgrade-tool)).
- **Python 3** -- only for the mutation-testing script `tests/mutation/run-mutation-tests.py`.
- **Git**, and the **GitHub CLI** (`gh`) for opening PRs and the release scripts.
- An IDE with .NET 10 support -- Visual Studio 2026, JetBrains Rider or VS Code with C# Dev Kit.

## Getting started

1. Fork `https://github.com/LimitlessSoft/LSCore`, clone your fork, and add the main repository as
   `upstream`, which is where you branch from:
   ```bash
   git clone https://github.com/<your-username>/LSCore.git
   cd LSCore
   git remote add upstream https://github.com/LimitlessSoft/LSCore.git
   git fetch upstream
   ```
   Your fork's own copy of `advance/*` goes stale. Always branch from `upstream/advance/X.Y.Z`.
2. Restore, build and test the whole solution:
   ```bash
   dotnet restore LSCore.sln
   dotnet build LSCore.sln
   dotnet test LSCore.sln
   ```
3. Only if you will bump versions: `cd tools/version-upgrade && npm install`.
4. Open `LSCore.sln` in your IDE.

In a fork, branch from the current `advance/X.Y.Z` branch, never from `main` -- see
[Contribution Protocol](contribution-protocol.md#3-branch-from-the-current-advance-branch).

## Working in a worktree

Maintainers working in the main repository never edit, build or test in the main checkout. The
main checkout stays on the current `advance/*` branch as a clean reference, which is what the
release preflight and the version bumper expect to find. Every task starts with:

```bash
sh .claude/skills/worktree/scripts/new-worktree.sh feature/<topic>
cd ../lscore-<topic>
```

The script:

- cuts the new branch from `origin/advance/<current>` -- the advance branch the main checkout is
  on, else the highest one on `origin` (override with `--base`, e.g. `--base main` for a hotfix);
- creates it `--no-track`, so a bare `git push` from the worktree can never target the advance
  branch itself;
- sets up the gitignored `node_modules` of `tools/version-upgrade`, copying it from the main
  checkout or running `npm install`.

`bin/`, `obj/` and `project.assets.json` already live inside each project directory, so builds in
different worktrees cannot clobber each other. Three things stay shared across worktrees: the
NuGet global cache (never `dotnet nuget locals all --clear` while another worktree may be
building), the global `csharpier` tool (don't install or upgrade it for one worktree), and the
sample-app ports (below).

The [worktree skill](../../.claude/skills/worktree/SKILL.md) is the authoritative procedure,
including `--here`, `--path` and the cleanup steps (`git worktree remove`, run from the main
checkout).

## Running sample applications

Sample apps live under `src/SampleApps/`; each is an ASP.NET Core Web API (the list is in
[Project Structure](../architecture/project-structure.md)). Their ports are fixed in
`launchSettings.json` and identical in every worktree, so pass an explicit port to avoid
colliding with an instance that is already running:

```bash
dotnet run --project src/SampleApps/Validation/Sample.Validation.Api --urls http://localhost:5401
```

Never kill a `dotnet run` you did not start -- another worktree or another person may own it.
