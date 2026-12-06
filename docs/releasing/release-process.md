# Release Process

What a release is, the steps in order, and the background the release tooling relies on: release
discussions, generated release notes and the public-docs version sweep. The
[release skill](../../.claude/skills/release/SKILL.md) is the authoritative, executable procedure
-- run its commands, not ones copied from here. Where the skill and reality disagree, see
[Known gaps](#known-gaps).

## What a release is

All 28 packages share one version (see [Versioning](versioning.md)). A release is *getting the
version bump onto `main`*; publishing is a side effect of that merge, not a separate step.

**Any push to `main` triggers `pack-and-publish-nuget.yml`**, which runs the 28 pack-and-push jobs
against nuget.org (see [Packaging and CI](packaging-and-ci.md#one-job-per-package)). No tag, manual
approval or GitHub release gates publishing. Because every push uses `--skip-duplicate`,
re-publishing an already published version is a harmless no-op -- and the flip side is that **a
merge without the version bump silently publishes nothing new.** Always confirm the bump commit is
in the release PR.

Branches and their protection are described in
[Branching and PRs](../contributing/branching-and-prs.md#branch-model). All work, the bump
included, happens in worktrees (see
[Development Setup](../contributing/development-setup.md#working-in-a-worktree)).

## The release, step by step

| # | Step | Skill section |
|---|---|---|
| 0 | **Preflight** `advance/X.Y.Z`: switches the checkout to the advance branch and fast-forwards it to `origin` (refuses on a dirty tree, on unpushed local commits, or if the branch is checked out in another worktree -- run it there instead), then checks the branch name against the config version, the project/job 1:1 rule, and that the solution builds. | [Preflight](../../.claude/skills/release/SKILL.md#preflight) |
| 1 | **Bump** in a `feature/version-bump-X.Y.Z` worktree with the version-upgrade tool, verify that only csprojs and the config changed and that every non-sample csproj under `src/` (29: 28 packages + `LSCore.Build`) carries the new version, then PR it into `advance/X.Y.Z` and merge once green. Nothing publishes yet. | [1. Bump the version](../../.claude/skills/release/SKILL.md#1-bump-the-version) |
| 2 | **Release PR** `advance/X.Y.Z` -> `main`, titled `Release X.Y.Z`. Merging it publishes. | [2. Merge to main](../../.claude/skills/release/SKILL.md#2-merge-to-main) |
| 3 | **Watch** the publish run. 28 parallel jobs can partially fail; re-running failed jobs is safe. nuget.org takes a few minutes to index a package after the push succeeds. | [3. Watch the publish](../../.claude/skills/release/SKILL.md#3-watch-the-publish) |
| 4 | **Tag** the merge commit on `main` (lightweight `vX.Y.Z`, not the bump commit), post the release discussion, create the GitHub release, then generate the release notes into both. | [4. Tag and create the release](../../.claude/skills/release/SKILL.md#4-tag-and-create-the-release) |
| 5 | **Sweep the public docs** to the new version, reviewing the diff before `--apply --push`. | [5. Refresh the public docs](../../.claude/skills/release/SKILL.md#5-refresh-the-public-docs) |
| 6 | **Open the next advance branch** from `main` and its `- preview` discussion. Leave `version-upgrade.config` alone -- it holds the released version. | [6. Open the next advance branch](../../.claude/skills/release/SKILL.md#6-open-the-next-advance-branch) |

Hotfixes and major releases deviate from this; see [Versioning](versioning.md#hotfix-releases).

## Release discussions

Every cycle has a `vX.Y.Z - preview` discussion, opened when the advance branch is cut, and a
`vX.Y.Z` announcement at release. Both carry a **`vX.Y.Z` label**, as does every change discussion
raised during the cycle; the release notes link to the label-filtered view
(`https://github.com/LimitlessSoft/LSCore/discussions?discussions_q=label%3A"v10.0.1"`). Change
discussions keep the workflow labels `accepted`, `implemented`, `on hold` and `wontfix` alongside
the version label.

`release-discussion.sh` (`--preview` at cycle start, no flag at release, `--dry-run` to write
nothing) creates the label if needed, posts into the first category that exists out of
`LSCORE_RELEASE_CATEGORY`, `Releases`, `General` -- so a renamed or removed category never blocks a
release -- applies the label and prints both URLs. It is idempotent: an existing label or
discussion is reused, matching titles case-insensitively because earlier cycles were inconsistent
(`v9.1.4 - preview` but `v9.1.5 - Preview`).

### Why labels, not a category per version

Releases 9.1.3 through 9.1.5 each had their own discussion category under a **Releases** section.
That was retired in 10.0.1:

| | |
|---|---|
| It had a ceiling | A repository may hold at most 25 discussion categories, and 9.1.3 -> 10.0.0 spent four. |
| It could not be automated | GraphQL has eight discussion mutations and none for categories; REST has no `discussions/categories` endpoint; and the sidebar section is UI-only -- `DiscussionCategory` has no group field. |

Labels have neither problem (`createLabel` and `addLabelsToLabelable` exist, `Discussion` implements
`Labelable`, no cap). The per-version categories were deleted and their discussions moved into one
permanent `Releases` category, keeping their version labels. v10.0.0 shipped before this existed
and had its notes link repaired afterwards, as did 9.1.3 and 9.1.5 once their categories were
removed.

## Release notes

Releases used to ship with a single "Release logs" link that said nothing about what changed.
`release-notes.sh X.Y.Z` (preview; `--apply` to write) assembles notes from the pull requests merged
since the previous tag -- each PR title is already a usable one-line entry -- and writes the same
text to the GitHub release **and** the announcement discussion, so the two never disagree. Run
`--apply` only once both exist; otherwise it warns and skips the missing one.

Entries are grouped **Features / Fixes / Internal**, sorted by PR number. Per PR, in order:

1. an `internal` label forces Internal;
2. a branch named for test, CI, skill or release plumbing is Internal: `feature/test-*`,
   `feature/tests-*`, `feature/ci-*`, `feature/release-*`, `feature/advance-*`, or any branch
   containing `skill`;
3. otherwise it is consumer-facing only if it touched a publishable project (`src/LSCore*`);
   changes confined to `src/SampleApps`, `tests/` or `.github/` are Internal.

A consumer-facing `bugfix/*` PR goes under Fixes, any other under Features. The version bump
(`feature/version-bump-*`) and the release merge (`advance/*`) are dropped as mechanics.

Both signals are needed because neither works alone: the .NET 10 upgrade (#221) touched **only
csprojs**, so a rule keyed on changed `.cs` files would have hidden the most consumer-visible change
of the release, while the CI pull request (#205) touched **nine `.cs` files** under `src/LSCore*`, so
a rule keyed on paths alone filed test scaffolding under Features. When a PR still lands in the
wrong group, label it `internal` rather than editing the notes -- the next run overwrites hand edits.

Edge cases:

- A range with no merged PRs (anything before the PR workflow) falls back to commit subjects under
  a single **Changes** heading.
- Only a discussion body starting with `vX.Y.Z is released.` -- the one `release-discussion.sh`
  writes -- is replaced; hand-written bodies on older discussions are reported and left alone.
- The footer links the label view only if that version's label exists, and the `compare`
  changelog only if there is a previous tag.

## Public docs sweep

The public site (`LSCore-docs`) states the current version and target framework in prose --
"targets **.NET 10.0** (version 10.0.0 at time of writing)", "currently `10.0.0`", per-package
version tables, the SDK prerequisite link. Nothing enforces any of it, so it went stale silently:
the site still advertised .NET 9 and 9.1.4.1 after 10.0.0 shipped, and its `Exceptions.md` had
drifted to 9.1.5 while its neighbours said 9.1.4.1.

`sync-public-docs.sh X.Y.Z` clones `LSCore-docs` into a temporary directory (or sweeps an existing
clone with `--repo <path>`), rewrites the prose under `docs/` and prints the diff. Without `--apply`
it writes nothing; `--apply` commits in the clone and prints its path; `--push` also pushes, and
GitHub Pages rebuilds from the default branch.

Two rules keep the sweep safe:

- **Only exact LSCore versions are rewritten.** A version token is replaced only if it is exactly a
  version this repository has released, read from its own `v*` tags. That keeps third-party
  versions on the same pages intact (`FluentValidation` 11.11.0 and `Newtonsoft.Json` 13.0.3 sit
  two lines from LSCore's version in the public `Validation.md`) and stops `9.0.1` from eating the
  `9.0.12` beside it.
- **Framework mentions are replaced by whole match.** `.NET <n>`, `net<n>.0` and `dotnet/<n>.0` are
  matched whole, not by anchoring on the old major: the repository still has `v1.x` tags, and
  anchoring on major `1` turned `.NET 10.0` into `.NET 100.0`, then `.NET 1000.0` on the next run.
  Whole-match replacement is idempotent, so a second sweep at the same version is a no-op.

Prose that must keep naming an older release is fenced off:

```markdown
<!-- version-sweep:ignore start -->
The 9.1.x line remains on NuGet and continues to target `net9.0`.
<!-- version-sweep:ignore end -->
```

The upgrade note on the docs landing page is wrapped this way; without the marker the sweep would
rewrite the very versions the note exists to talk about.

## Known gaps

Places where the release skill, its scripts and the repository disagree. They are recorded here
rather than silently fixed in either place.

- **`main` protection.** The skill says the `advance/*` protection "does not extend to `main`,
  which takes the release merge directly". In fact `main` has its own classic branch protection:
  a pull request with **one approving review** (code-owner review is enabled but there is no
  `CODEOWNERS` file), no required status checks, not enforced on admins, and a bypass for one
  maintainer. So the release PR needs an approval or that maintainer's bypass, and nothing on
  `main` re-runs the build before the publish jobs start.
- **Preflight's version check.** The skill says preflight verifies "the config version matches the
  branch name". `preflight.sh` actually checks that the branch names the next patch or next minor
  after the config version, and only **warns** otherwise (e.g. on a major) -- it never fails on it.
- **Preflight builds in the main checkout.** Preflight must run where the advance branch is
  checked out, normally the main checkout, and it runs `dotnet build LSCore.sln` there (logging to
  `/tmp/lscore-preflight-build.log`) -- contrary to the rule that nothing is built in the main
  checkout.
- **Major releases miss a workflow.** The skill's major-version checklist names only
  `pack-and-publish-nuget.yml` and `build-and-test.yml` for the `dotnet-version` bump.
  `mutation-testing.yml` installs the SDK too (in both its jobs), and the architecture test checks
  every workflow, so it must be bumped as well (see [Versioning](versioning.md#major-releases)).
- **The `internal` label does not exist.** The skill and `release-notes.sh` rely on an `internal`
  PR label, but the repository has none. Create it (`gh label create internal`) the first time it
  is needed.
- **Discussion title matching differs between the scripts.** `release-discussion.sh` finds an
  existing discussion case-insensitively; `release-notes.sh` looks for the announcement with an
  exact `vX.Y.Z` title match. A discussion the first script reused under different casing would not
  be found by the second, and its body would not be updated. Both only search the 100 most recently
  created discussions.
- **No hotfix back-merge.** Neither the skill nor these docs say how a hotfix merged into `main`
  gets back into the open `advance/*` branch, and `advance/*` accepts changes only through PRs with
  green checks.
