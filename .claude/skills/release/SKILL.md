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

Then it verifies: solution builds, the config version matches the branch name, the host
Discussions category exists, and that packable projects and workflow jobs are still 1:1. Fix
anything it reports before bumping.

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

Merging *this* PR is what publishes. Confirm the bump commit is in it before merging — the
protection on `advance/*` does not extend to `main`, which takes the release merge directly.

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

Then create the release discussion and its label, and use the URL it prints as the release notes:

```bash
bash .claude/skills/release/scripts/release-discussion.sh X.Y.Z            # --dry-run to preview
gh release create vX.Y.Z --title "vX.Y.Z" --notes "[Release logs](<printed URL>)"
```

The script is idempotent — an existing label or discussion is reused, never duplicated — so
re-running it after a partial failure is safe. See
[Release discussions](#release-discussions) for what it does and why.

### 5. Open the next advance branch

```bash
git checkout main && git pull
git checkout -b advance/<next> && git push -u origin advance/<next>
```

Contributors branch from here and PR back into it; it is not merged to `main` until its release.
Leave `version-upgrade.config` alone — it holds the *released* version and the bumper derives the
next one from it.

Nothing to do for Discussions at this point — the per-version label is created by
`release-discussion.sh` at release time. To open the cycle's `vX.Y.Z - preview` discussion, post it
in the host category and label it `vX.Y.Z` so it groups with the rest of the cycle.

## Release discussions

Every release gets a `vX.Y.Z` discussion, and every discussion from that cycle — the
`vX.Y.Z - preview`, the individual change threads — carries a `vX.Y.Z` **label**. The release notes
link to the label-filtered view, which collects them all:

```
https://github.com/LimitlessSoft/LSCore/discussions?discussions_q=label%3A"v10.0.1"
```

```bash
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --dry-run   # preview, writes nothing
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1
```

It ensures the `vX.Y.Z` label exists, creates the discussion in the host category, applies the
label, and prints both the discussion URL and the release-notes URL. Re-running is safe: an
existing label or discussion with the same title is reused rather than duplicated.

**Why labels and not a category per version.** Releases 9.1.3 through 9.1.5 each had their own
category, which is why v10.0.0 shipped with a dead notes link — nobody created `v10-0-0`. That
could never be automated: GitHub's GraphQL schema has `createDiscussion`, `updateDiscussion` and
the rest, but nothing for categories, and REST has no categories endpoint at all. Labels do have
`createLabel` and `addLabelsToLabelable`, and `Discussion` implements `Labelable` — so a label
gives the same per-cycle grouping and is fully automatable.

The one thing left by hand is the single **host category**, created once, ever:

```bash
bash .claude/skills/release/scripts/check-discussions-category.sh
```

It defaults to a category named `Releases`; `LSCORE_RELEASE_CATEGORY` points the scripts at a
different one. Preflight runs this check, so a missing host category fails the release rather than
surfacing as a dead link afterwards.

## Major versions

`node version-upgrade.js --upgrade-major` bumps `X.Y.Z` to `X+1.0.0`, rewriting the csprojs and
committing exactly like a patch or minor bump. Never hand-edit `version-upgrade.config` to fake a
major (e.g. setting `9.9.9` so a minor bump yields `10.0.0`) — that corrupts the recorded history,
and hand-editing 29 csprojs instead silently publishes at the wrong version if one is missed.

What makes a major different is everything *around* the bump. The major number tracks the targeted
.NET version (`10.x.x` -> `net10.0`), so releasing one also means:

- retargeting `<TargetFramework>` in every csproj under `src/` and in `tests/Directory.Build.props`;
- moving the `Microsoft.*` packages onto the matching wave, and refreshing third-party ones;
- bumping `dotnet-version` in `.github/workflows/pack-and-publish-nuget.yml` and
  `build-and-test.yml`, and the base images in the sample app Dockerfiles;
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

## Adding a new package to the release

A new publishable project needs all three, or it will silently never publish:

1. A `dotnet pack` + `dotnet nuget push` job in `.github/workflows/pack-and-publish-nuget.yml`.
2. A `ProjectReference` from `src/LSCore.Build/LSCore.Build.csproj`.
3. Pack metadata in its csproj — `<Description>`, `RepositoryUrl`, `PackageLicenseFile`,
   `PackageReadmeFile`, plus the `None`/`Content` items pulling in `LICENSE` and `README.md`.
   `<Description>` is what the preflight check keys on to consider a project publishable.
