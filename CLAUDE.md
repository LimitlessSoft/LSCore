# LSCore

.NET 10.0 library collection for simplifying ASP.NET Core API development.

## Documentation

- **Internal docs** (architecture, module internals, build/release process, contributing): Markdown under `docs/` in this repo, starting at `docs/README.md` and organised as `architecture/`, `modules/` (one page per module), `contributing/` and `releasing/`. They change through the same PRs as the code — when a change makes a page wrong, fix the page in that PR. (The old GitHub wiki, `LSCore.wiki`, is retired; don't edit or read it.)
- **Public docs** (usage docs, API reference): published at https://core.wiki.limitlesssoft.com (custom domain; the `limitlesssoft.github.io/LSCore-docs` URL redirects there) and written as Markdown under `docs/` in `git@github.com:LimitlessSoft/LSCore-docs.git`, which GitHub Pages builds from the default branch. The old `LSCore-docs/wiki` is a stub that only redirects there — edit the repo, not the wiki.

When you need context about project architecture, module internals, coding conventions, build/release process, or how to add new features, read the relevant page under `docs/` first.

## ⚠️ Always work in a worktree

**Never edit, build or test in the main checkout. Every task starts by creating a worktree.**

```sh
sh .claude/skills/worktree/scripts/new-worktree.sh feature/<topic>
cd ../lscore-<topic>
```

New branches are cut from the current `advance/*` branch, never from `main` — `main` only
receives release merges, and any push to it publishes all 28 NuGet packages. PR back into the
advance branch you started from.

`advance/*` is protected and nobody can bypass it: every change arrives through a pull request
with `Build and test` and `Format` green. That includes the release version bump, which gets its
own PR like anything else. Direct pushes are rejected; creating a new `advance/*` branch is not. Use the `worktree` skill (`.claude/skills/worktree/`) for the
full procedure, the cleanup steps, and the few things that stay shared across worktrees
(the NuGet global cache, the global `csharpier` tool, sample-app ports).

## Project Structure

- `src/` -- all library source code, organized as `LSCore.{Module}/{Layer}` (Contracts/Domain/DependencyInjection)
- `src/SampleApps/` -- working sample applications for each feature
- `tools/` -- version upgrade tooling

## Conventions

- All projects share a synchronized version number
- Layering: Contracts (interfaces) -> Domain (implementation) -> DependencyInjection (registration + middleware)
- DI methods: `builder.Add{Feature}()` for registration, `app.Use{Feature}()` for middleware
- Code style enforced by CSharpier
- Public API is approved, not assumed: `tests/LSCore.Architecture.Tests/ApprovedApi/*.verified.txt`
  snapshots the public surface of every published package. An intentional API change means copying
  the failing test's `.received.txt` over the matching `.verified.txt` **in the same PR**, so the
  change is reviewable in the diff. An unintentional one is a breaking change to 28 packages.
