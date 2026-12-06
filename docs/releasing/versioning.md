# Versioning

Why every LSCore package shares one version number, what the version means, how the
version-upgrade tool rewrites it, and the two cases the tool does not cover: hotfixes and major
releases.

## Synchronized versioning

All 28 published packages -- and `LSCore.Build` -- carry the same `<Version>`. A release always
publishes all of them together from one commit, so LSCore packages with the same version number
were built and shipped together. An architecture test fails if any `src/` project drifts from the
shared version, so a hand edit that misses a csproj cannot slip through.

The last released version is the one in `tools/version-upgrade/version-upgrade.config`; the next
release is developed on the `advance/*` branch named for it.

## Version format

`major.minor.patch` for ordinary releases, tracked in `tools/version-upgrade/version-upgrade.config`.

- **Major** tracks the targeted .NET version: `10.x.x` targets `net10.0`. A major release is a
  retarget, not just a bigger number -- see [Major releases](#major-releases).
- **Minor** and **patch** are ordinary releases from an `advance/*` branch. The release preflight
  expects the advance branch to be named for the next patch or next minor after the config version.
- **Hotfixes** add a fourth segment (`9.1.4.1`) -- see [Hotfix releases](#hotfix-releases).

## Version-upgrade tool

`tools/version-upgrade/` is a small Node.js tool that bumps `<Version>` in every package csproj and
commits the change.

| File | Purpose |
|---|---|
| `version-upgrade.js` | Parses each csproj with `fast-xml-parser`, sets the version, writes it back with 2-space indentation, then runs `version-upgrade.sh`. |
| `version-upgrade.sh` | `git add ../../.` and `git commit -m "Version upgrade to <version>"`. |
| `version-upgrade.config` | JSON holding the last **released** version, e.g. `{"currentVersion":"10.0.0"}`. |
| `package.json` | Depends on `fast-xml-parser` (`^4.4.0`). |

What a run does:

1. Reads the last released version from `version-upgrade.config`.
2. Computes the next one: patch by default (`10.0.0` -> `10.0.1`), `--upgrade-minor`
   (`10.0.0` -> `10.1.0`) or `--upgrade-major` (`10.0.0` -> `11.0.0`). `--upgrade-major` wins if
   both flags are given.
3. Finds every csproj under the top-level `src/` directories whose name contains `LSCore` -- every
   package plus `LSCore.Build`; `src/SampleApps` is skipped.
4. Sets `Project.PropertyGroup.Version` in each and writes it back. A csproj that fails to parse
   or write is logged (`Error processing ...`) and **skipped**; the run carries on and still
   commits. That is why the release verifies the count of bumped csprojs afterwards.
5. Writes the new version to `version-upgrade.config`.
6. Runs `version-upgrade.sh`, which stages **the whole repository** and commits.

Consequences:

- Run it from inside `tools/version-upgrade` -- paths resolve relative to the cwd.
- Run it from a clean tree, or unrelated changes ride along in the version commit.
- `node_modules` is gitignored. `new-worktree.sh` copies it from the main checkout or runs
  `npm install`, and only warns if it can do neither; then run `npm install` yourself.
- The 2-space indentation is the established csproj format; `.csharpierignore` excludes csprojs so
  CSharpier never fights it (see [Conventions](../contributing/conventions.md#csharpier)).
- Only maintainers bump, on a dedicated `feature/version-bump-X.Y.Z` branch PR'd into the advance
  branch -- the exact procedure is step 1 of the [release process](release-process.md#the-release-step-by-step).

Never hand-edit `version-upgrade.config` to fake a bump (e.g. setting `9.9.9` so a minor yields
`10.0.0`): it corrupts the recorded version history. Hand-editing the csprojs instead publishes at
the wrong version if one is missed.

## Hotfix releases

A hotfix patches the current release from `main` with a four-segment version (e.g. `9.1.4.1`). The
bumper cannot produce these, so:

1. Create the branch from `main`:
   `sh .claude/skills/worktree/scripts/new-worktree.sh hotfix/9.1.4.1 --base main`.
2. Apply the fix.
3. Set `<Version>` to the hotfix version by hand in every `src/LSCore*` csproj, `LSCore.Build`
   included (the single-version architecture test requires them to agree).
4. Open a PR into `main`; merging it publishes through the normal workflow.
5. Open a second PR from the same hotfix branch into the open `advance/X.Y.Z` branch, keeping the
   advance branch's csproj versions when resolving conflicts. `advance/*` only takes PRs, so this
   is the only way back; without it the next release silently reverts the fix.

`version-upgrade.config` is **not** updated -- it keeps the three-segment base, so config and
csprojs legitimately disagree afterwards. The next ordinary bump continues from the config
(`9.1.4` + hotfix `9.1.4.1` -> next release `9.1.5`).

The [release skill](../../.claude/skills/release/SKILL.md#hotfixes) covers hotfixes in the same
terms.

## Major releases

Because the major tracks the .NET version, a major release retargets the whole solution.
`node version-upgrade.js --upgrade-major` handles only the version number; everything else lands
first, as ordinary PRs into the advance branch, with the bump as the last PR against a clean tree:

- retarget `<TargetFramework>` in every csproj under `src/` and in `tests/Directory.Build.props`;
- move the `Microsoft.*` packages onto the matching wave and refresh third-party ones;
- bump `dotnet-version` in **every** workflow under `.github/workflows/` -- `build-and-test.yml`,
  `mutation-testing.yml` and `pack-and-publish-nuget.yml` all install the SDK -- and the base image
  tags in the sample-app Dockerfiles;
- update the pinned versions in `expectedDependencies` in
  `tests/LSCore.Architecture.Tests/DependencyContractTests.cs`;
- re-approve `tests/LSCore.Architecture.Tests/ApprovedApi/*.verified.txt` if the framework or a
  dependency moved the public surface (see [Testing](../contributing/testing.md#approved-public-api));
- call out the consumer-visible breaks in the release notes.

The architecture tests catch most omissions: a csproj on the old framework, a
`Microsoft.Extensions.*` or `Microsoft.EntityFrameworkCore*` package off the target major, a
workflow installing the wrong SDK, a sample Dockerfile on the old base image. Other `Microsoft.*`
packages (e.g. `Microsoft.AspNetCore.Authentication.JwtBearer`) are **not** checked.

The release preflight only warns on a major (it recognises next-patch and next-minor), and the
[release skill](../../.claude/skills/release/SKILL.md#major-versions) is the procedure.
