# Build and Release (Internal)

This document covers the LSCore build project, version upgrade tooling, and the release process.

---

## LSCore.Build Project

**Location:** `src/LSCore.Build/LSCore.Build.csproj`

The `LSCore.Build` project is a non-publishable aggregation project (it has no `<Description>`, so
the preflight does not treat it as a package). Building it compiles nearly every packable project
in one step, catching cross-project compilation errors early. It sets
`<Configuration>Release</Configuration>` in its property group and carries the shared `<Version>`
(the bumper rewrites it with the rest; an architecture test checks it matches).

It does **not** pack anything: packages are produced one project at a time by the publish workflow
(see [NuGet Packaging](#nuget-packaging)). CI's **Build and test** job builds the whole
`LSCore.sln`, which covers everything `LSCore.Build` misses.

The project itself contains no source code (no `.cs` files). It is purely a `.csproj` with project
references. The `README.md` next to it still describes packing the build output with `tar`; nothing
in CI or the release scripts does that, so treat it as a leftover.

### Referenced Projects

The build project references 24 of the 28 packages directly:

| Area | Projects |
|---|---|
| API Client | `LSCore.ApiClient.Rest`, `LSCore.ApiClient.Rest.DependencyInjection` |
| Authentication | `LSCore.Auth.Key.DependencyInjection`, `LSCore.Auth.Permission.Contracts`, `LSCore.Auth.Permission.DependencyInjection`, `LSCore.Auth.Permission.Domain`, `LSCore.Auth.Role.Contracts`, `LSCore.Auth.Role.DependencyInjection`, `LSCore.Auth.Role.Domain`, `LSCore.Auth.UserPass.Contracts`, `LSCore.Auth.UserPass.DependencyInjection`, `LSCore.Auth.UserPass.Domain` |
| Dependency Injection | `LSCore.DependencyInjection` |
| Exceptions | `LSCore.Exceptions`, `LSCore.Exceptions.DependencyInjection` |
| Logging | `LSCore.Logging` |
| Mapper | `LSCore.Mapper.Contracts`, `LSCore.Mapper.Domain` |
| Repository | `LSCore.Repository.Contracts`, `LSCore.Repository` |
| Sort and Page | `LSCore.SortAndPage.Contracts`, `LSCore.SortAndPage.Domain` |
| Validation | `LSCore.Validation.Contracts`, `LSCore.Validation.Domain` |

`LSCore.Auth.Contracts` and `LSCore.Auth.Key.Contracts` are not referenced directly but are built
transitively. `LSCore.Common.Contracts` and `LSCore.Common.Extensions` are **not built at all** by
`LSCore.Build` -- a known gap, recorded in `knownProjectsMissingFromLSCoreBuild` in
`tests/LSCore.Architecture.Tests/PackagingMetadataTests.cs`. Adding them to `LSCore.Build` makes
that test fail on purpose; delete the entries from the list when you do.

When a new LSCore package is created, a corresponding `<ProjectReference>` must be added to `LSCore.Build.csproj`.

---

## Version Upgrade Tooling

**Location:** `tools/version-upgrade/`

A Node.js tool that bumps the `<Version>` element in every `.csproj` file under `src/` and commits the change. All LSCore packages share a single version number.

### Files

| File | Purpose |
|---|---|
| `version-upgrade.js` | Main script. Parses `.csproj` XML with `fast-xml-parser`, updates `<Version>`, writes files back (2-space indentation -- the established csproj format, excluded from CSharpier by `.csharpierignore`), then runs the shell script. |
| `version-upgrade.sh` | Post-update shell script. Stages all changes and creates a git commit with the message `"Version upgrade to {version}"`. |
| `version-upgrade.config` | JSON file tracking the last **released** version. Example: `{"currentVersion":"10.0.0"}` |
| `package.json` | Node.js dependencies. Requires `fast-xml-parser` (^4.4.0). |

### How It Works

1. Reads `version-upgrade.config` to determine the current version.
2. Computes the next version:
   - **Patch bump** (default): increments the third segment (`10.0.0` becomes `10.0.1`).
   - **Minor bump** (`--upgrade-minor` flag): increments the second segment and resets patch to zero (`10.0.0` becomes `10.1.0`).
   - **Major bump** (`--upgrade-major` flag): increments the first segment and resets the rest (`10.0.0` becomes `11.0.0`). The major tracks the targeted .NET version, so a major bump is never routine -- see [Major Releases](#major-releases).
3. Recursively finds every `.csproj` file under the top-level `src/` directories whose name contains `LSCore` (so `src/SampleApps` is skipped and `LSCore.Build` is included).
4. Parses each `.csproj` as XML, sets `Project.PropertyGroup.Version` to the new version, and writes it back.
   A csproj that fails to parse or write is logged (`Error processing ...`) and **skipped** -- the
   run carries on and still commits. That is why the release verifies every csproj afterwards (see
   [step 1](#1-bump-the-version)).
5. Updates `version-upgrade.config` with the new version.
6. Runs `version-upgrade.sh`, which:
   - Stages all changes under the repository root (`git add ../../.`).
   - Commits with the message `"Version upgrade to {version}"`.

### Running the Tool

Must be run from inside `tools/version-upgrade` (paths are resolved relative to the cwd) and from a
clean tree. `node_modules` is gitignored: `new-worktree.sh` copies it from the main checkout if it
is there, otherwise runs `npm install`, and only warns if neither Node's `npm` nor a copy is
available -- in that case run `npm install` yourself.

```bash
cd tools/version-upgrade

# Install dependencies (first time only)
npm install

# Patch bump (e.g., 10.0.0 -> 10.0.1)
node version-upgrade.js

# Minor bump (e.g., 10.0.0 -> 10.1.0)
node version-upgrade.js --upgrade-minor

# Major bump (e.g., 10.0.0 -> 11.0.0)
node version-upgrade.js --upgrade-major
```

### Version Format

LSCore uses a three-segment version (`major.minor.patch`) for standard releases tracked in `version-upgrade.config`. Hotfix releases add a fourth segment (e.g., `9.1.4.1`) which is applied manually outside this tool.

---

## NuGet Packaging

Each LSCore project is an independent NuGet package. The `.csproj` files include standard NuGet packaging metadata:

```xml
<PropertyGroup>
    <Version>10.0.0</Version>
    <RepositoryUrl>https://github.com/LimitlessSoft/LSCore</RepositoryUrl>
    <PackageLicenseFile>LICENSE</PackageLicenseFile>
    <PackageRequireLicenseAcceptance>True</PackageRequireLicenseAcceptance>
    <PackageReadmeFile>README.md</PackageReadmeFile>
    <Description>Package description here</Description>
</PropertyGroup>
```

Both the `LICENSE` file and `README.md` are included in each package via `<None>` and `<Content>` items with `Pack=True`.

The paths are relative to the csproj, so they resolve to `src/LICENSE` and `src/README.md` (one
level up for the top-level projects, `..\..\` for the nested ones) -- not the repository-root
`README.md`. The architecture tests (`PackagingMetadataTests.cs`) check every publishable project
carries this metadata.

Packages are produced one project at a time, exactly as the publish workflow does:

```bash
dotnet pack src/LSCore.DependencyInjection/LSCore.DependencyInjection.csproj -c Release
```

---

## CI Workflows

All workflows under `.github/workflows/` run on the self-hosted `limitless-runners` and install
the `10.0.x` SDK.

| Workflow | Trigger | What it does |
|---|---|---|
| `build-and-test.yml` | PRs and pushes to `main` and `advance/**` | **Build and test**: restore, Release build of `LSCore.sln`, `dotnet test` under `dotnet-coverage`, and coverage floors (95% line, 90% branch) over the shipped assemblies. **Format**: `csharpier check .` with CSharpier pinned to 1.3.0. **Vulnerable packages**: advisory scan, never blocks. The first two are the required checks on `advance/*`. |
| `mutation-testing.yml` | Nightly (03:00 UTC) and manual | Runs `tests/mutation/run-mutation-tests.py` with a 95% score floor, plus an advisory Stryker.NET job. Not a PR gate. |
| `pack-and-publish-nuget.yml` | Push to `main`, or manual | 28 independent `dotnet pack` + `dotnet nuget push --skip-duplicate` jobs, one per package. See below. |

---

## Release Process

All 28 published packages share one version number. A release is *getting the version bump onto
`main`* -- publishing is a side effect of that merge, not a separate step.

The repository skill at `.claude/skills/release/` is the executable version of this section; the
steps below are what it automates.

### The branch model

Work lands on `advance/X.Y.Z`, named for the version it will release. That branch is protected by a
ruleset covering `refs/heads/advance/*`, and nobody can bypass it: every change arrives through a
pull request with **Build and test** and **Format** green. That includes the version bump itself.
Creating a new `advance/*` branch is allowed; pushing directly to one is not.

`main` receives only release merges. **Any push to `main` triggers
`.github/workflows/pack-and-publish-nuget.yml`**, which runs 28 independent `dotnet pack` +
`dotnet nuget push --skip-duplicate` jobs against nuget.org. No tag, no manual approval and no
GitHub release gates publishing.

Because `--skip-duplicate` is used, re-pushing an already published version is a harmless no-op.
The practical consequence runs the other way: **if the version bump is missing from the merge, the
release silently publishes nothing new.** Always confirm the bump commit is in the PR.

Work happens in a git worktree, never in the main checkout:

```bash
sh .claude/skills/worktree/scripts/new-worktree.sh feature/<topic>
cd ../lscore-<topic>
```

### Preflight

```bash
bash .claude/skills/release/scripts/preflight.sh advance/X.Y.Z
```

It moves the checkout onto that advance branch and fast-forwards it to `origin` first, so every
check runs against the commit the release will actually contain rather than a stale local copy.
The switch happens only from a clean tree, so a dirty tree fails immediately. It then verifies that
the solution builds, that the branch version is the next patch or next minor after the config
version (anything else, such as a major, is only a warning), and that packable projects and publish
jobs are still 1:1 -- a project with pack metadata but no workflow job would silently never ship.

It stops rather than guessing if the advance branch is checked out in another worktree -- run it
from that worktree instead, which is normally the main checkout -- or if the branch has local
commits that are not on `origin`. Because it leaves the checkout on the advance branch, the bump
worktree created next is cut from the right base.

### 1. Bump the version

The bumper stages the entire repository (`version-upgrade.sh` runs `git add ../../.`), so the tree
must be clean first or unrelated files ride along in the version commit.

```bash
sh .claude/skills/worktree/scripts/new-worktree.sh feature/version-bump-X.Y.Z
cd ../lscore-version-bump-X.Y.Z
cd tools/version-upgrade && node version-upgrade.js
```

Verify, then land it on the advance branch like any other change:

```bash
git show --stat HEAD | head -5           # only csprojs and the config
grep -c "<Version>X.Y.Z</Version>" $(git ls-files 'src/**/*.csproj') | grep -c ':1$'
git push -u origin feature/version-bump-X.Y.Z
gh pr create --base advance/X.Y.Z --head feature/version-bump-X.Y.Z --title "Version upgrade to X.Y.Z"
```

The `grep` should count every non-sample csproj under `src/` (29 today: the 28 packages plus
`LSCore.Build`); a lower number means the bumper skipped one. Merge the PR once **Build and test**
and **Format** are green. Nothing publishes yet -- this PR targets the advance branch.

### 2. Merge to main

```bash
git checkout advance/X.Y.Z && git pull
gh pr create --base main --head advance/X.Y.Z --title "Release X.Y.Z"
```

Merging *this* PR is what publishes. Confirm the bump commit is in it first. The `advance/*`
ruleset does not apply to `main`: `main` has its own classic branch protection, which requires a
pull request with one approving review but **no status checks**, does not apply to admins, and
grants one maintainer a bypass. Nothing on `main` re-checks the build before the publish jobs run.

### 3. Watch the publish

28 jobs run in parallel, and a partial failure leaves some packages published and others not.

```bash
gh run list --workflow pack-and-publish-nuget.yml --limit 1
gh run watch <run-id>
```

Re-running failed jobs is safe -- the succeeded ones become no-ops. Note that nuget.org takes a few
minutes to index a new package after the push reports success, so a package missing from the API
immediately afterwards is normal.

### 4. Tag, announce, release

Tags are lightweight and point at the **merge commit on `main`**, not at the bump commit.

```bash
git checkout main && git pull
git tag vX.Y.Z && git push origin vX.Y.Z

bash .claude/skills/release/scripts/release-discussion.sh X.Y.Z
gh release create vX.Y.Z --title "vX.Y.Z" --notes "[Release logs](<URL the script prints>)"
```

See [Release discussions](#release-discussions) for what that script does.

Then write what actually changed into both:

```bash
bash .claude/skills/release/scripts/release-notes.sh X.Y.Z            # preview
bash .claude/skills/release/scripts/release-notes.sh X.Y.Z --apply    # write both
```

Run `--apply` only after the release and the discussion exist; otherwise it warns and skips the
missing one. See [Release notes](#release-notes).

### 5. Refresh the public docs

The public site states the current version and target framework in prose -- "targets **.NET 10.0**
(version 10.0.0 at time of writing)", "currently `10.0.0`", the per-package version tables, the SDK
prerequisite link. Nothing enforces any of it, so it goes stale silently: the site still advertised
.NET 9 and 9.1.4.1 after 10.0.0 shipped, and `Exceptions.md` had drifted to 9.1.5 while its
neighbours still said 9.1.4.1.

```bash
bash .claude/skills/release/scripts/sync-public-docs.sh X.Y.Z            # show the diff
bash .claude/skills/release/scripts/sync-public-docs.sh X.Y.Z --apply --push
```

It clones `LSCore-docs` into a temporary directory, rewrites the prose under `docs/` and prints
the diff. Without `--apply` it writes nothing, so the diff is reviewed before the site moves.
`--apply` commits in the clone; `--push` also pushes, and Pages rebuilds from the default branch
(`--apply` alone leaves the clone in place and prints its path). `--repo <path>` sweeps an existing
clone instead. See [Public docs sweep](#public-docs-sweep).

### 6. Open the next advance branch

```bash
git checkout main && git pull
git checkout -b advance/<next> && git push -u origin advance/<next>
bash .claude/skills/release/scripts/release-discussion.sh <next> --preview
```

Contributors branch from here and PR back into it; it is not merged to `main` until its release.
Leave `version-upgrade.config` alone -- it holds the *released* version, and the bumper derives the
next one from it.

---

## Release discussions

Every cycle has a `vX.Y.Z - preview` thread, opened when the advance branch is cut, and a `vX.Y.Z`
announcement at release. Both carry a **`vX.Y.Z` label**, as does every change discussion raised
during the cycle, and the release notes link to the label-filtered view collecting them:

```
https://github.com/LimitlessSoft/LSCore/discussions?discussions_q=label%3A"v10.0.1"
```

```bash
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --preview   # cycle opens
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1             # at release
bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --dry-run   # writes nothing
```

The script creates the label if needed, posts the discussion into the `Releases` category, applies
the label, and prints both URLs. It is idempotent -- an existing label or discussion is reused, never
duplicated -- so re-running after a partial failure is safe. Title matching is case-insensitive,
because earlier cycles were inconsistent (`v9.1.4 - preview` but `v9.1.5 - Preview`).

Change discussions keep the existing workflow labels -- `accepted`, `implemented`, `on hold`,
`wontfix` -- alongside the version label.

### Why labels, not a category per version

Releases 9.1.3 through 9.1.5 each had their own discussion category, nested under a **Releases**
section. That convention was retired in 10.0.1 for two independent reasons:

| | |
|---|---|
| It had a ceiling | a repository may hold at most 25 discussion categories, and 9.1.3 -> 10.0.0 spent four of them |
| It could not be automated | GraphQL exposes eight discussion mutations and none for categories; REST has no `discussions/categories` endpoint; and the Releases sidebar section is UI-only -- `DiscussionCategory` has no group field and no such type exists in the schema |

Labels have neither problem: `createLabel` and `addLabelsToLabelable` exist, `Discussion` implements
`Labelable`, and there is no cap. The old per-version categories were deleted and their discussions
moved into a single permanent `Releases` category, retaining their version labels. v10.0.0 shipped
before this existed and had to have its notes link repaired afterwards, along with 9.1.3 and 9.1.5
once their categories were removed.

The script resolves its target category as `LSCORE_RELEASE_CATEGORY`, then `Releases`, then
`General`, so a release is never blocked on a category that has been renamed or removed.

---

## Release notes

A release used to ship with notes consisting of one "Release logs" link, which said nothing about
what changed. `release-notes.sh` assembles them from the pull requests merged since the previous
tag -- every PR title is already a serviceable one-line description -- and writes them to the
GitHub release **and** the release discussion body, so the two never disagree.

Entries are grouped **Features / Fixes / Internal**, sorted by PR number, with a footer linking the
label view and a `compare` changelog. Grouping is decided per pull request, in order:

1. an `internal` label on the PR forces it into Internal;
2. a branch named for test, CI, skill or release plumbing is Internal (`feature/test-*`,
   `feature/tests-*`, `feature/ci-*`, `feature/release-*`, `feature/advance-*`, or any branch
   containing `skill`);
3. otherwise it is consumer-facing only if it touched a publishable project (`src/LSCore*`) --
   changes confined to `src/SampleApps`, `tests/` or `.github/` are not.

A consumer-facing PR whose branch is `bugfix/*` goes under Fixes; every other one under Features.

Both signals are needed because neither is sufficient alone. The .NET 10 upgrade (#221) touched
**only csprojs**, so a rule keyed on changed `.cs` files would have hidden the single most
consumer-visible change of the release; the CI pull request (#205) touched **nine `.cs` files**
under `src/LSCore*`, so a rule keyed on paths alone filed test scaffolding under Features.

When a pull request still lands in the wrong group, label it `internal` rather than editing the
notes by hand -- a later run overwrites hand edits. The repository has no `internal` label yet;
create it (`gh label create internal`) the first time it is needed.

The version bump (`feature/version-bump-*`) and the release merge (`advance/*`) are dropped; they
are mechanics, not changes.

A range with no merged pull requests (anything before the PR workflow) falls back to commit
subjects under a single **Changes** heading. The script only replaces a discussion body that starts
with `vX.Y.Z is released.` -- the one `release-discussion.sh` writes -- and leaves hand-written
bodies alone. The footer links the label view only if that version's label exists, and the
`compare` changelog only if there is a previous tag.

---

## Public docs sweep

`sync-public-docs.sh` rewrites a version token only when that token is **exactly a version this
repository has released** -- the set is read from its own `v*` tags. That is what keeps third-party
versions on the same pages intact (`FluentValidation` 11.11.0, `Newtonsoft.Json` 13.0.3 both sit two
lines from LSCore's own version in `Validation.md`), and it stops `9.0.1` from eating the `9.0.12`
next to it.

Framework mentions -- `.NET <n>`, `net<n>.0`, `dotnet/<n>.0` -- are replaced by **whole match**,
not by anchoring on the old major. Anchoring looks like the obvious approach and is wrong here: the
repository still carries `v1.x` tags, so major `1` matched the prefix of `.NET 10.0` and turned it
into `.NET 100.0`, then `.NET 1000.0` on the next run. Whole-match replacement is idempotent, so
sweeping twice at the same version is a no-op.

Prose that deliberately names an older release is protected with a marker:

```markdown
<!-- version-sweep:ignore start -->
The 9.1.x line remains on NuGet and continues to target `net9.0`.
<!-- version-sweep:ignore end -->
```

The upgrade note on the docs landing page is wrapped this way. Without it the sweep would rewrite
the very versions that note exists to talk about -- anything that must keep naming an old release
needs the marker.

---

## Hotfix Release

Hotfix versions use a fourth version segment (e.g., `9.1.4.1`). These are applied manually:

1. Create a branch from `main` (e.g., `sh .claude/skills/worktree/scripts/new-worktree.sh hotfix/9.1.4.1 --base main`).
2. Apply the fix.
3. Manually update the `<Version>` in every `src/LSCore*` `.csproj` to the hotfix version (an architecture test requires them to agree) -- the bumper cannot produce four-segment versions.
4. Open a PR into `main`; merging it publishes through the same workflow.

The `version-upgrade.config` file is **not** updated for hotfix releases -- it continues tracking the three-segment base version, so config and csprojs legitimately disagree afterwards. The next ordinary bump reads the config and continues from there (`9.1.4` + hotfix `9.1.4.1` -> next release `9.1.5`).

## Major Releases

The major number tracks the targeted .NET version (`10.x.x` -> `net10.0`), so a major release is a
retarget of the whole solution rather than a bigger bump. `node version-upgrade.js --upgrade-major`
handles the version itself; everything around it has to land first, as ordinary PRs into the
advance branch:

- retarget `<TargetFramework>` in every `.csproj` under `src/` and in `tests/Directory.Build.props`;
- move the `Microsoft.*` packages onto the matching wave and refresh the third-party ones;
- bump `dotnet-version` in every workflow under `.github/workflows/` (all three install the SDK),
  and the base image tags in the sample app Dockerfiles;
- update the pinned versions in `expectedDependencies` in
  `tests/LSCore.Architecture.Tests/DependencyContractTests.cs` to match the refreshed packages;
- re-approve `tests/LSCore.Architecture.Tests/ApprovedApi/*.verified.txt` if the framework or a
  dependency moved the public surface;
- call out the consumer-visible breaks in the release notes.

The architecture tests enforce most of this: they fail if a `.csproj` is left on the old framework,
if a `Microsoft.Extensions.*` or `Microsoft.EntityFrameworkCore*` package is off the target major
(other `Microsoft.*` packages such as `Microsoft.AspNetCore.Authentication.JwtBearer` are not
checked), if a workflow installs the wrong SDK, or if a sample Dockerfile still names the old base
image tag.

Never hand-edit `version-upgrade.config` to fake a major bump -- it corrupts the recorded version
history, and hand-editing the csprojs instead publishes at the wrong version if one is missed.

