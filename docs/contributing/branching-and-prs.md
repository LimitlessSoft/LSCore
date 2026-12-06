# Branching and Pull Requests

The branch model, how the branches are protected, and the rules for commits and pull requests.
The [commit](../../.claude/skills/commit/SKILL.md) and
[open-pr](../../.claude/skills/open-pr/SKILL.md) skills are the authoritative procedures; this page
summarises them and explains why they look the way they do.

## Branch model

| Branch | Purpose | Cut from | Merges into |
|---|---|---|---|
| `main` | Released code. Every push publishes all 28 NuGet packages. | -- | -- |
| `advance/X.Y.Z` | Development for the next version, named for the version it will release (e.g. `advance/10.0.1`). | `main`, after a release | `main`, at its release |
| `feature/<topic>`, `bugfix/<topic>` | One change each. | the current `advance/*` | that `advance/*` |
| `feature/version-bump-X.Y.Z` | The release version bump. | the `advance/*` being released | that `advance/*` |
| `hotfix/X.Y.Z.N` | Critical patch to the current release (e.g. `hotfix/9.1.4.1`). | `main` | `main` |

Never commit to `main` or open a feature PR against it: it only receives release merges, and the
publish workflow fires on any push (see [Release Process](../releasing/release-process.md)). The
`bugfix/*` prefix matters beyond naming -- the release notes file a consumer-facing `bugfix/*` PR
under Fixes, and some other prefixes under Internal (see
[Release notes](../releasing/release-process.md#release-notes)).

### Protection

- **`advance/*`** -- a ruleset on `refs/heads/advance/*` that nobody can bypass. Every change,
  the release version bump included, arrives through a pull request with the **Build and test**
  and **Format** checks green. It does not require an approving review. Direct pushes are
  rejected; creating a new `advance/*` branch is allowed.
- **`main`** -- classic branch protection, separate from the ruleset: a pull request with one
  approving review (code-owner review is also switched on, but the repository has no
  `CODEOWNERS` file), **no required status checks**, not enforced on admins, and a bypass for one
  maintainer. Nothing on `main` re-runs the build before the publish jobs start. The release
  skill describes this differently; see
  [Known gaps](../releasing/release-process.md#known-gaps).

## Contributing workflow

1. Check what is in flight: the current cycle's `vX.Y.Z - preview` thread and the `vX.Y.Z` label
   in [Discussions](https://github.com/LimitlessSoft/LSCore/discussions).
2. Propose new features in
   [Request Feature](https://github.com/LimitlessSoft/LSCore/discussions/categories/request-feature)
   before implementing them; report bugs in
   [Issues](https://github.com/LimitlessSoft/LSCore/issues).
3. Branch from the current `advance/X.Y.Z` -- via the worktree script in the main repository (see
   [Development Setup](development-setup.md#working-in-a-worktree)), or
   `git checkout -b feature/<topic> advance/X.Y.Z` in a fork.
4. Commit, push, and open a PR into that `advance/X.Y.Z`.

Questions and release planning also go to Discussions; there is a Discord at
<https://discord.gg/PTWERkBV>.

## Commits

Summary of the [commit skill](../../.claude/skills/commit/SKILL.md):

- Subject of 50 characters or less, imperative ("Add", not "Added"), saying what the change does,
  no trailing period.
- A body is optional for trivial changes and expected for behaviour changes: it explains the
  *why*. Breaking changes name the version that carries them (`Breaking (10.0.0): ...`) and
  reference the issue.
- **No attribution trailers** -- no `Co-Authored-By: Claude ...`, `Generated with ...` or any
  other tool footer. A commit is authored by the person who ran it.
- Never commit on `main`.

## Pull requests

Summary of the [open-pr skill](../../.claude/skills/open-pr/SKILL.md):

1. Before pushing, format and test: `csharpier format .`, then `dotnet build LSCore.sln` and
   `dotnet test LSCore.sln`.
2. **Always pass `--base` explicitly.** `gh` auto-detects `main` as the base, which is wrong here:
   ```bash
   gh pr create --base advance/X.Y.Z --head feature/<topic> --title "..."
   ```
   The only PR into `main` is the release merge.
3. **Keep the description short**: one or two sentences on what changed and why; bullets (at most
   four) only for genuinely separable changes. No headings, `## Summary` scaffolding, checklists
   or test plans. Breaking changes are the exception worth spelling out -- name the version and
   what consumers must do.
4. **No issue references in the body** (`Fixes #172`, `Closes #...`, bare `#172`). Attach the
   issues through the PR's Development panel instead, which closes them on merge:
   ```bash
   sh .claude/skills/open-pr/scripts/link-issues.sh <pr-number> <issue-number>...
   ```
5. Wait for **Build and test** and **Format** -- the `advance/*` ruleset requires both (what they
   run: [Testing](testing.md#ci-gates)).

Never force-push or rewrite a PR branch's history. If the PR changes the public API or makes a
doc wrong, the snapshot and the doc change ride in the same PR (see
[Testing](testing.md#approved-public-api)).
