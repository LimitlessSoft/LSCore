# LSCore Internal Documentation

How LSCore works inside and how it is built, tested and released — for contributors, maintainers
and agents. How to *use* the libraries is documented on the
[public docs site](https://core.wiki.limitlesssoft.com).

These pages live next to the code they describe and change through the same pull requests.
Each fact lives on exactly one page; other pages link to it.

## Architecture

- [Overview](architecture/overview.md) — layering rules, the module dependency graph, external
  dependencies, cross-cutting design, design principles
- [Project structure](architecture/project-structure.md) — directory layout, the 28 published
  packages, sample apps, tests, solution folders

## Modules

How each module works inside: request flows, registration, edge cases pinned by tests, and the
reasons behind non-obvious design choices.

- [Dependency injection](modules/dependency-injection.md) — assembly scanning, conventions, the
  static service locator used by Mapper and Validation
- [Exceptions](modules/exceptions.md) — the exception middleware and the exception→status mapping
- [Auth](modules/auth.md) — Key, UserPass, Role and Permission middlewares, attributes, auth context
- [Auth: UserPass tokens](modules/auth-userpass-tokens.md) — JWT issue, validation, refresh,
  revocation, password hashing
- [Repository](modules/repository.md) — base repository behaviour, soft delete, entity maps, `LSCoreDbContext`
- [Validation](modules/validation.md) — validator dispatch, the error payload
- [Mapper](modules/mapper.md) — mapper resolution and collection mapping
- [Sort and page](modules/sort-and-page.md) — dynamic sorting, pagination, request validation
- [API client](modules/api-client.md) — request building, status handling, `HttpClient` lifetime
- [Common and logging](modules/common-and-logging.md) — the small utility packages

## Contributing

- [Contribution protocol](contributing/contribution-protocol.md) — the steps every change goes
  through, from proposal to release; start here
- [Development setup](contributing/development-setup.md) — prerequisites, worktrees, sample apps
- [Branching and pull requests](contributing/branching-and-prs.md) — branch model, protections,
  commits, PRs
- [Conventions](contributing/conventions.md) — code style, naming, file organisation
- [Adding a module](contributing/adding-a-module.md) — the new-package checklist, and adding a
  feature to an existing module
- [Testing](contributing/testing.md) — test layout, approved public API, architecture tests,
  coverage, mutation testing

## Releasing

- [Packaging and CI](releasing/packaging-and-ci.md) — `LSCore.Build`, NuGet metadata, the CI workflows
- [Versioning](releasing/versioning.md) — synchronized versions, the version bumper, hotfix and
  major releases
- [Release process](releasing/release-process.md) — the release at a glance, release discussions
  and notes, the public docs sweep, known gaps in the release skill

The procedures themselves are the skills under [`.claude/skills/`](../.claude/skills/) —
`worktree`, `commit`, `open-pr` and `release`. These pages explain them; when a page and a skill
disagree, check reality and fix whichever is wrong.

---

## Updating these docs

LSCore documentation is split in two:

| Docs | Audience | Content | Where it lives |
|---|---|---|---|
| **Internal docs** | Contributors and maintainers | Architecture, internals, contributing, build and release | `docs/` in this repository |
| **Public docs site** | Library consumers | Usage, getting started, API reference, samples | https://core.wiki.limitlesssoft.com |

The GitHub wikis (`LSCore.wiki` and `LSCore-docs/wiki`) are retired; don't read, edit or link
them. `LSCore-docs/wiki` is a stub that only redirects to the site, so editing it publishes nothing.

### Internal docs

Edit the pages in your worktree and include the change in the same pull request as the code it
describes. If a change makes a page wrong — a type name, a default, a step in the release
process — fix the page in that PR.

- Put a page in the folder for its kind: `architecture/`, `modules/`, `contributing/` or
  `releasing/`. File names are lowercase kebab-case.
- A new page gets an entry in this index.
- Link with relative paths (`../modules/auth.md#key-middleware`) so links work on GitHub and in an
  editor. After moving or renaming a heading, check the anchors that point at it.
- Internals only: how and why it works. Usage tutorials belong on the public site.

### Public docs

The site is a Jekyll build served by GitHub Pages from `docs/` in the
[`LSCore-docs`](https://github.com/LimitlessSoft/LSCore-docs) repository, on the custom domain in
`docs/CNAME` (`limitlesssoft.github.io/LSCore-docs` redirects there). Pushing to the default branch
republishes the site.

```bash
git clone git@github.com:LimitlessSoft/LSCore-docs.git
cd LSCore-docs/docs
# edit, then commit and push
```

Public pages carry Jekyll front matter (`layout`, `title`, `nav_order`). Keep it when editing, and
copy it from a sibling page when adding one, or the page won't appear in the site navigation.

### Keeping the two in sync

- **New module:** an internal page under `modules/` *and* usage docs on the site.
- **API change** (renamed method, changed signature, new parameter): both.
- **Architecture or convention change:** `docs/`; the site too if it changes how consumers use
  the library.
- **Bug fix or internal refactor with no API change:** `docs/` only, if anything it describes changed.
- **Release:** the public pages name the target framework and current version in prose. The
  release sweeps these automatically (see [the public docs sweep](releasing/release-process.md)), so
  there is no manual step. Prose that must keep naming an older release needs a
  `<!-- version-sweep:ignore -->` marker around it.

When in doubt, update both.

Questions, feature requests and bug reports: see [Branching and pull requests](contributing/branching-and-prs.md).
