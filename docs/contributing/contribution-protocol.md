# Contribution Protocol

The steps every change goes through, from idea to release. The other pages under
[Contributing](../README.md#contributing) are reference for the individual steps.

## 1. Agree on the change before writing it

| You have | Do this |
|---|---|
| A bug | Open an [issue](https://github.com/LimitlessSoft/LSCore/issues/new/choose) with the LSCore version, what happened, what you expected, and the smallest code that reproduces it. |
| A security vulnerability | Don't open a public issue. Report it privately from the repository's **Security** tab (**Report a vulnerability**). |
| A feature or API change | Propose it in [Request Feature](https://github.com/LimitlessSoft/LSCore/discussions/categories/request-feature) and wait for it to be marked `accepted`. A feature PR without an accepted proposal may be closed, however good the code is. |
| A question | Ask in [Discussions](https://github.com/LimitlessSoft/LSCore/discussions) or on [Discord](https://discord.gg/PTWERkBV). |

Small fixes need no proposal: typos, documentation, and bug fixes that change no public API.

## 2. Pick it up

Issues labelled `up for grabs` are open to anyone. Comment on the issue to claim it before you start,
so two people don't build the same thing, and check the current cycle's `vX.Y.Z - preview` thread in
[Discussions](https://github.com/LimitlessSoft/LSCore/discussions) to see what is already in
progress. If you stop working on something, say so on the issue so someone else can pick it up.

| Label | Meaning |
|---|---|
| `up for grabs` | Open to any contributor; claim it with a comment |
| `accepted` | Agreed; it is going to be implemented |
| `on hold` | Agreed in principle, but not being worked on now |
| `implemented` | Merged into an `advance/*` branch, shipping in the next release |
| `wontfix` | Decided against; a PR for it will be closed |
| `vX.Y.Z` | Planned for, or shipped in, that release |

## 3. Branch from the current advance branch

Work happens on `advance/X.Y.Z`, the branch for the next release, **never** on `main`: `main` only
receives release merges, and every push to it publishes all 28 NuGet packages. There is one
`advance/*` branch at a time; find it with
`git ls-remote --heads https://github.com/LimitlessSoft/LSCore.git 'advance/*'`.

Name the branch for what it does. The prefix decides where the change is listed in the release notes:

| Prefix | For | Release notes |
|---|---|---|
| `feature/<topic>` | New behaviour, improvements, docs | Features |
| `bugfix/<topic>` | Fixing something that is wrong | Fixes |
| `feature/test-*`, `feature/ci-*` | Tests, CI, tooling | Internal |

From a fork (set up as in [Development Setup](development-setup.md#getting-started)):

```bash
git fetch upstream
git switch -c feature/my-change upstream/advance/X.Y.Z
```

Maintainers working in the main repository use the worktree script instead; see
[Development Setup](development-setup.md#working-in-a-worktree).

## 4. Make the change

- One concern per PR. A bug fix and the refactor you made along the way are two PRs.
- Put code in the right layer (Contracts, Domain or DependencyInjection); see
  [Adding a Module or Feature](adding-a-module.md).
- Add tests. CI enforces 95% line and 90% branch coverage over the shipped assemblies; see
  [Testing](testing.md#ci-gates).
- If the public API changed on purpose, copy the failing test's
  `tests/LSCore.Architecture.Tests/ApprovedApi/<Package>.received.txt` over the matching
  `.verified.txt` in the same PR. If you didn't mean to change the API, fix the code instead: the
  change would break every consumer of that package.
- Update `docs/` in the same PR if the change makes a page wrong, and the public docs if it changes
  how consumers use the library; see [Updating these docs](../README.md#updating-these-docs).
- Commit subjects are 50 characters or less, imperative, with no trailing period ("Add X", not
  "Added X.").

## 5. Check it locally

```bash
csharpier format .
dotnet build LSCore.sln
dotnet test LSCore.sln
```

These are the same checks CI runs. **Build and test** and **Format** must both pass before a PR can
merge.

## 6. Open the pull request

- **Base: `advance/X.Y.Z`.** GitHub defaults the base to `main`; change it.
- **Title:** what the change does, in the imperative ("Add retry policy to REST client"). The title
  becomes the change's line in the release notes, as written.
- **Body:** one or two sentences on what changed and why. Spell out breaking changes and what
  consumers must do about them. No `## Summary` scaffolding, checklists or test plans.
- **Issues:** don't write `Fixes #123` or `#123` in the body. Name the issue in a comment on the PR,
  and a maintainer links it through the **Development** panel, which closes it on merge.

## 7. Review and merge

CI starts on your PR once a maintainer approves the run. Every PR from a fork needs that approval,
because CI runs on the project's own machines. A maintainer reviews the PR.
Answer comments by pushing new commits to the same branch; don't force-push over a review in
progress. Once the checks are green and the review is done, a maintainer merges it. You don't need
to rebase onto later changes to the advance branch unless there is a conflict.

If the advance branch is released while your PR is open, retarget it to the new `advance/*` branch
(**Edit** next to the PR title) and merge that branch into yours.

## 8. Release

Merged changes ship in the next release of all 28 packages, which a maintainer cuts from the advance
branch (see [Release Process](../releasing/release-process.md)). The release notes list your PR under its
title, and the discussion with the release's `vX.Y.Z` label collects what went into it.
