---
name: release
description: Release a new LSCore version — bump the synchronized version, merge to main to publish all 28 NuGet packages, tag, create the GitHub release, and open the next advance branch. Use when asked to release, publish, cut a version, ship to NuGet, or prepare the next advance branch.
---

# Releasing LSCore

All 28 published packages share one synchronized version number. A release is
"get the version bump onto `main`" — publishing is a side effect of that merge.

## How it actually works

1. Work lands on `advance/X.Y.Z` (branch named for the version it will release).
2. `tools/version-upgrade` rewrites `<Version>` in **every** `src/LSCore*` csproj and commits.
   Like every other change to an advance branch, that commit reaches it through a pull request.
3. That branch is PR'd into `main` and merged.
4. **Any push to `main` triggers `.github/workflows/pack-and-publish-nuget.yml`**, which runs 28
   independent `dotnet pack` + `dotnet nuget push --skip-duplicate` jobs against nuget.org.
   Nothing else gates publishing — no tag, no manual approval, no release required.
5. The merge commit on `main` is tagged `vX.Y.Z` (lightweight) and a GitHub release is created.
6. A fresh `advance/<next>` branch is opened for the following version.

Because `--skip-duplicate` is used, re-pushing an already-published version is a harmless no-op.
The practical consequence is the reverse: **if the version bump is missing from the merge, the
release silently publishes nothing new.** Always confirm the bump commit is in the PR.

## Preflight

Run from the repo root. The version comes from the advance branch name, so pass it when the
checkout is not already on that branch:

```bash
bash .claude/skills/release/scripts/preflight.sh advance/X.Y.Z
```

It **starts by moving the checkout onto that advance branch and fast-forwarding it to
`origin`**, then runs every check against that latest commit — checking a stale local copy
would pass on code the release does not contain. The switch happens only from a clean tree, so
a dirty working tree fails immediately, before anything else runs.

Then it verifies: the solution builds (in a throwaway worktree of the branch, so the checkout
itself is never built in), the branch names the next patch or next minor after the config version
(anything else, e.g. a major, is only a warning — see "Major releases"), and packable projects and
workflow jobs are still 1:1. Fix anything it reports before bumping.

It stops rather than guessing if the advance branch is checked out in another worktree (run
preflight from there instead), or if the branch has local commits that are not on `origin`.

Because it leaves the checkout on the advance branch, the bump worktree created in step 1 is cut
from the right base automatically.

## Steps

### 1. Bump the version

`advance/*` is protected: changes must arrive through a pull request with `Build and test` and
`Format` green, and nobody can bypass that. So the bump is committed on its own branch and PR'd in,
the same as any other change.

```bash
sh .claude/skills/worktree/scripts/new-worktree.sh feature/version-bump-X.Y.Z
cd ../lscore-version-bump-X.Y.Z
```

The bumper stages the **entire repo** (`version-upgrade.sh` runs `git add ../../.`), so the working
tree must be clean first or unrelated files ride along in the version commit.

```bash
cd tools/version-upgrade
node version-upgrade.js                 # patch:  10.0.0 -> 10.0.1
node version-upgrade.js --upgrade-minor # minor:  10.0.0 -> 10.1.0
node version-upgrade.js --upgrade-major # major:  10.0.0 -> 11.0.0
```

Must be run from inside `tools/version-upgrade` — it resolves paths relative to the cwd. It reads
the *previous released* version from `version-upgrade.config`, computes the next one, rewrites every
`src/LSCore*` csproj, updates the config, and commits `Version upgrade to X.Y.Z`.

It writes csprojs via `fast-xml-parser` with 2-space indentation. That is the established format for
these files, so a bump produces exactly one changed line per csproj. Do not "fix" that indentation
to satisfy CSharpier — it will be rewritten on the next bump.

A major bump is never a routine one — it retargets the whole solution. See
[Major versions](#major-versions) below before running it.

Verify before pushing:

```bash
git show --stat HEAD | head -5                       # only csprojs + the config
grep -c "<Version>X.Y.Z</Version>" $(git ls-files 'src/**/*.csproj') | grep -c ':1$'
```

Then land it on the advance branch:

```bash
git push -u origin feature/version-bump-X.Y.Z
gh pr create --base advance/X.Y.Z --head feature/version-bump-X.Y.Z --title "Version upgrade to X.Y.Z"
```

Merge it once the checks are green. Nothing publishes yet — this PR targets the advance branch.

### 2. Merge to main

```bash
git checkout advance/X.Y.Z && git pull
gh pr create --base main --head advance/X.Y.Z --title "Release X.Y.Z"
```

Merging *this* PR is what publishes. Confirm the bump commit is in it before merging. `main` has
its own branch protection: the PR needs one approving review (or a maintainer's bypass), but it
has **no required status checks** — nothing on `main` re-runs the build before the publish jobs
start, so the advance branch's green checks are the only gate.

### 3. Watch the publish

28 jobs run in parallel; a partial failure leaves some packages published and others not.

```bash
gh run list --workflow pack-and-publish-nuget.yml --limit 1
gh run watch <run-id>
```

If some jobs fail, fix and re-run the failed jobs — `--skip-duplicate` makes the succeeded ones
no-ops, so a full re-run is safe.

### 4. Tag and create the release

Tags are lightweight and point at the **merge commit on `main`**, not the bump commit.

```bash
git checkout main && git pull
git tag vX.Y.Z && git push origin vX.Y.Z
```

Then post the release announcement and use the URL it prints as the release notes:

```bash
bash .claude/skills/release/scripts/release-discussion.sh X.Y.Z           # --dry-run to preview
gh release create vX.Y.Z --title "vX.Y.Z" --notes "[Release logs](<printed URL>)"
```

Idempotent — an existing discussion with that title is reused, never duplicated — so re-running
after a partial failure is safe. See [Release discussions](#release-discussions).

Then write what actually changed into both:

```bash
bash .claude/skills/release/scripts/release-notes.sh X.Y.Z            # preview
bash .claude/skills/release/scripts/release-notes.sh X.Y.Z --apply    # write both
```

`release-notes.sh` builds the notes from the pull requests merged since the previous release and
writes them to the GitHub release **and** the discussion body, replacing the bare link. Run it once
the release and the discussion exist. See [Release notes](#release-notes).

### 5. Refresh the public docs

The public site states the current version and target framework in prose -- "targets **.NET 10.0**
(version 10.0.0 at time of writing)", "currently `10.0.0`", the package tables, the SDK
prerequisite link. Nothing enforces those, so they go stale silently: the site still advertised
.NET 9 and 9.1.4.1 after 10.0.0 shipped.

```bash
bash .claude/skills/release/scripts/sync-public-docs.sh X.Y.Z            # show the diff
bash .claude/skills/release/scripts/sync-public-docs.sh X.Y.Z --apply --push
```

It clones `LSCore-docs`, rewrites the prose, and prints the diff; without `--apply` it writes
nothing. Pushing to the default branch republishes the site. See
[Public docs sweep](#public-docs-sweep) for what it will and will not touch.

### 6. Open the next advance branch

```bash
git checkout main && git pull
git checkout -b advance/<next> && git push -u origin advance/<next>
```

Contributors branch from here and PR back into it; it is not merged to `main` until its release.
Leave `version-upgrade.config` alone — it holds the *released* version and the bumper derives the
next one from it.

Then open the cycle's preview discussion:

```bash
bash .claude/skills/release/scripts/release-discussion.sh <next> --preview
```

That creates the `vX.Y.Z` label too, so change discussions raised during the cycle can be tagged
with it as they come in.

## Release discussions

Every cycle has a `vX.Y.Z - preview` thread opened when the advance branch is cut, and a `vX.Y.Z`
announcement at release. Both carry a **`vX.Y.Z` label**, as does every change discussion raised
during the cycle, and the release notes link to the label-filtered view that collects them:

```
https://github.com/LimitlessSoft/LSCore/discussions?discussions_q=label%3A"v10.0.1"
```

```bash
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --preview   # cycle opens
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1             # at release
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --dry-run   # writes nothing
```

Idempotent — an existing label or discussion is reused, never duplicated — so re-running after a
partial failure is safe. Reuse matches titles case-insensitively, because past cycles were
inconsistent (`v9.1.4 - preview` but `v9.1.5 - Preview`) and an exact match would post a
near-duplicate.

**Why labels and not a category per version.** Releases 9.1.3 through 9.1.5 each had their own
category, nested under the **Releases** section. Two things make that a dead end:

| | |
|---|---|
| It has a ceiling | a repository may hold at most 25 discussion categories, and 9.1.3 -> 10.0.0 spent four |
| It cannot be automated | GraphQL exposes eight discussion mutations and none for categories; REST has no `discussions/categories` endpoint; and the Releases section is UI-only — `DiscussionCategory` has no group field and no such type exists in the schema |

Labels have neither problem: `createLabel` and `addLabelsToLabelable` exist, `Discussion` implements
`Labelable`, and there is no cap. The old per-version categories have been deleted; their discussions
were moved into `Releases` and keep their version labels.

Discussions are posted into the first category that exists out of `LSCORE_RELEASE_CATEGORY`,
`Releases`, then `General`, so making a `Releases` category later moves new releases into it with
no code change. Change discussions keep the existing workflow labels — `accepted`, `implemented`,
`on hold`, `wontfix` — alongside the version label.

## Release notes

A release used to ship with notes consisting of one "Release logs" link, which said nothing about
what changed. `release-notes.sh` assembles them from the pull requests merged since the previous
tag -- every PR title is already a serviceable one-line description -- and writes them to the
GitHub release *and* the release discussion body.

```bash
bash .claude/skills/release/scripts/release-notes.sh 10.0.1            # print them
bash .claude/skills/release/scripts/release-notes.sh 10.0.1 --apply    # write both
```

Entries are grouped **Features / Fixes / Internal**, sorted by PR number, with a footer linking the
label view and a `compare` changelog. Grouping is decided per PR, in order:

1. an `internal` label on the PR forces it into Internal;
2. a branch named for test, CI, skill or release plumbing is Internal;
3. otherwise it is consumer-facing only if it touched a publishable project (`src/LSCore*`) --
   changes confined to `src/SampleApps`, `tests/` or `.github/` are not.

Neither signal works alone, which is why both are used: the .NET 10 upgrade touched only csprojs,
while the CI pull request touched nine `.cs` files under `src/LSCore*`. When a PR still lands in the
wrong group, label it `internal` rather than editing the notes by hand — the next run overwrites
hand edits.

The version bump and the release merge are dropped; they are mechanics, not changes.

**Releases with no pull requests.** Anything before the PR workflow has no merge commits to read,
and an empty "What's changed" would assert that nothing changed. For those ranges the notes fall
back to commit subjects, which carry their own weight — "Validator resolved as Singleton",
"Write exception message to response body" — and the heading becomes **Changes**, since there are
no branch prefixes to classify against.

**It will not overwrite a body it did not write.** Older release discussions have hand-written
bodies — "Post release feedback discussion" plus a curated list of what shipped. Only a discussion
body starting with `vX.Y.Z is released.` is replaced; anything else is reported and left alone.

The footer adapts too: the label view is linked only when that version's label exists, and the
`compare` changelog only when there is a previous tag — the first release has neither.

## Public docs sweep

`sync-public-docs.sh` only rewrites a version token when that token is **exactly a version this
repository has released** -- the set comes from its own `v*` tags. That is what keeps third-party
versions on the same pages intact (`FluentValidation` 11.11.0, `Newtonsoft.Json` 13.0.3) and stops
`9.0.1` from eating the `9.0.12` next to it.

Framework mentions are rewritten by whole match -- `.NET <n>`, `net<n>.0`, `dotnet/<n>.0` all take
the new major. They are matched whole rather than by the old major on purpose: this repo has `v1.x`
tags, and anchoring on major `1` rewrote `.NET 10.0` into `.NET 100.0`, then `.NET 1000.0` on the
next run. Whole-match replacement is idempotent -- a second sweep at the same version is a no-op.

Prose that deliberately names an older release is protected with a marker:

```markdown
<!-- version-sweep:ignore start -->
The 9.1.x line remains on NuGet and continues to target `net9.0`.
<!-- version-sweep:ignore end -->
```

The upgrade note on the docs landing page is wrapped this way; without it, the next sweep would
rewrite the very versions the note exists to talk about.

## Major versions

`node version-upgrade.js --upgrade-major` bumps `X.Y.Z` to `X+1.0.0`, rewriting the csprojs and
committing exactly like a patch or minor bump. Never hand-edit `version-upgrade.config` to fake a
major (e.g. setting `9.9.9` so a minor bump yields `10.0.0`) — that corrupts the recorded history,
and hand-editing 29 csprojs instead silently publishes at the wrong version if one is missed.

What makes a major different is everything *around* the bump. The major number tracks the targeted
.NET version (`10.x.x` -> `net10.0`), so releasing one also means:

- retargeting `<TargetFramework>` in every csproj under `src/` and in `tests/Directory.Build.props`;
- moving the `Microsoft.*` packages onto the matching wave, and refreshing third-party ones;
- bumping `dotnet-version` in every workflow that installs the SDK —
  `.github/workflows/pack-and-publish-nuget.yml`, `build-and-test.yml` and both jobs of
  `mutation-testing.yml` (an architecture test checks all of them) — and the base images in the
  sample app Dockerfiles;
- re-approving `tests/LSCore.Architecture.Tests/ApprovedApi/*.verified.txt` if the framework or a
  dependency changed the public surface;
- calling out the consumer-visible breaks in the release notes.

Land all of that first, as ordinary PRs into the advance branch. The bump itself is the last such
PR, against a clean tree.

## Hotfixes

Hotfixes branch from `main` as `hotfix/X.Y.Z.N` and use a fourth version segment
(e.g. `9.1.4.1`). The bumper cannot produce these — the csprojs are edited by hand and
`version-upgrade.config` is left at the three-part version, so config and csprojs legitimately
disagree after a hotfix. The next ordinary bump reads the config and continues from there
(`9.1.4` + hotfix `9.1.4.1` -> next release `9.1.5`).

Once the hotfix is merged into `main` and published, bring the fix into the open advance branch
with a second PR from the same `hotfix/X.Y.Z.N` branch into `advance/X.Y.Z` (resolve conflicts in
that PR; keep the advance branch's csproj versions). `advance/*` accepts changes only through PRs
with green checks, so this is the only way back — skipping it means the next release silently
reverts the fix.

## Adding a new package to the release

A new publishable project needs all three, or it will silently never publish (the architecture
tests additionally need a `ProjectReference` from `tests/LSCore.TestKit/LSCore.TestKit.csproj`
and an approval test — see `docs/contributing/adding-a-module.md`):

1. A `dotnet pack` + `dotnet nuget push` job in `.github/workflows/pack-and-publish-nuget.yml`.
2. A `ProjectReference` from `src/LSCore.Build/LSCore.Build.csproj`.
3. Pack metadata in its csproj — `<Description>`, `RepositoryUrl`, `PackageLicenseFile`,
   `PackageReadmeFile`, plus the `None`/`Content` items pulling in `LICENSE` and `README.md`.
   `<Description>` is what the preflight check keys on to consider a project publishable.
