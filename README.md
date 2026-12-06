# LSCore
LSCore is collection of libraries aiming to simplify the development of .NET applicaitons.

Its core principles are Simplicity and Abstraction. To that end, features are divided into separate libraries. This gives you the flexibility to include only the library containing the functionality you need, preventing your codebase from being cluttered with unnecessary code.

It is free and open-sourced, do whatever you want with it.

Usage documentation: https://core.wiki.limitlesssoft.com
Internal documentation for contributors (architecture, module internals, build and release): [`docs/`](docs/README.md)
Join discord for discussions: https://discord.gg/PTWERkBV

# Latest release
![GitHub Release](https://img.shields.io/github/v/release/LimitlessSoft/LSCore)

# Contribution
Contributions are welcome. The [contribution protocol](docs/contributing/contribution-protocol.md) describes the full process. In short:
- **Bugs:** open an [issue](https://github.com/LimitlessSoft/LSCore/issues/new/choose).
- **Features and API changes:** propose them in [Request Feature](https://github.com/LimitlessSoft/LSCore/discussions/categories/request-feature) first, and start once the proposal is accepted. Issues labelled `up for grabs` are open to anyone; comment on one to claim it.
- **Code:** fork the repository, branch from the current `advance/X.Y.Z` branch, and open the PR back into that branch. Never target `main`: a merge to `main` publishes every package.

# (Maintainer Note) Upgrading nuget version
All projects have synchronized versions. When development is done, to upgrade versions go to `/tools/version-upgrade` and run `node version-upgrade.js`
This tool will update version number inside all projects and commit upgrade with appropriate message
If you want to upgrade minor version, add --upgrade-minor at the end of the command
Important!!! - run from withing the folder!

