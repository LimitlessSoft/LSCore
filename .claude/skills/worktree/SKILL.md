---
name: worktree
description: Set up an isolated git worktree before changing anything in LSCore, branched off the right advance/* base, so parallel work never collides in the main checkout. Use whenever starting a feature, fix, refactor or experiment in this repo, or when asked to work on a branch.
---

# Set up a worktree

All work on this repo happens in a worktree, never in the main checkout. The main
checkout stays on the current `advance/*` branch as a clean reference — it is what
the release skill and the version bumper expect to find.

## Create one

```sh
sh .claude/skills/worktree/scripts/new-worktree.sh <branch>
```

```sh
# typical
sh .claude/skills/worktree/scripts/new-worktree.sh feature/auth-refresh
# -> ../lscore-auth-refresh, new branch off origin/advance/<current>

# explicit base or path
sh .claude/skills/worktree/scripts/new-worktree.sh hotfix/9.1.5.1 --base main
sh .claude/skills/worktree/scripts/new-worktree.sh feature/x --path ~/work/x

# set up the current checkout in place (installs the gitignored bits only)
sh .claude/skills/worktree/scripts/new-worktree.sh --here
```

Then **work from that directory** — every later command in the task runs there.

Branch names follow the repo's conventions: `feature/<topic>`, `bugfix/<topic>`,
`hotfix/X.Y.Z.N`. An existing local or remote branch is checked out as-is; anything
else is created from the base.

## What the script guarantees

- **The right base.** New branches are cut from `origin/advance/<current version>`
  (the branch of the version they will ship in), not from `main`. `main` only ever
  receives release merges. Override with `--base`.
- **No inherited upstream.** A new branch is created `--no-track`, so a bare
  `git push` from the worktree can never target the advance branch itself.
- **`tools/version-upgrade` works.** Its `node_modules` is gitignored, so a fresh
  worktree has none; the script copies the main checkout's copy, or runs `npm install`.

Everything else is already per-worktree: `bin/`, `obj/` and NuGet's `project.assets.json`
all live inside the project directories, so builds in different worktrees cannot
clobber each other.

## Working in it

```sh
dotnet build LSCore.sln            # whole solution
dotnet build src/LSCore.Auth/...   # one project
csharpier format .                 # style, enforced by .csharpierrc
```

Sample apps under `src/SampleApps/` have **fixed ports** in their `launchSettings.json`,
which are the same in every worktree. When running one, pass an explicit port so it
cannot collide with an instance another worktree (or the user) is already running:

```sh
dotnet run --project src/SampleApps/Validation/Sample.Validation.Api --urls http://localhost:5401
```

## Rules

- Never build, edit or test in the main checkout — create a worktree first.
- PR back into the `advance/*` branch you started from, never directly into `main`.
  A merge to `main` publishes all 28 NuGet packages; see the `release` skill.
- The NuGet global cache (`~/.nuget/packages`) is shared across worktrees. Concurrent
  restores are safe; **never** run `dotnet nuget locals all --clear` while another
  worktree might be building.
- `csharpier` is a global dotnet tool, so its version is shared. Don't install or
  upgrade it to satisfy one worktree.
- Never kill a `dotnet run` you did not start in this session — another worktree or
  the user may be running a sample app.
- Version bumps run in their own `feature/version-bump-X.Y.Z` worktree and reach the
  `advance/*` branch through a PR (see the `release` skill). `version-upgrade.sh` runs
  `git add ../../.`, so the tree must be clean.

## Cleaning up

```sh
git worktree remove ../lscore-<topic>     # add --force if it has build output
git worktree prune
```

Run these from the main checkout — removing the directory you are standing in leaves
the shell without a working directory.
