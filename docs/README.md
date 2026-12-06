# LSCore Internal Documentation

Internal documentation for LSCore contributors and maintainers.

For public documentation, see the [public docs site](https://core.wiki.limitlesssoft.com).

These pages live next to the code they describe and change through the same pull requests.
If your change makes something here wrong — a type name, a default, a step in the release
process — fix the page in the same PR. Link between pages with relative paths (`Auth.md#section`)
so the links work on GitHub and in an editor alike.

---

## Contents

- [Architecture Overview](Architecture.md) -- High-level architecture, module dependency graph, design principles
- [Project Structure](Project-Structure.md) -- Directory layout, all projects, naming conventions
- [Contributing](Contributing.md) -- Dev setup, branching, code style, PR process
- [Build and Release](Build-and-Release.md) -- Build project, version tooling, release process
- [Dependency Injection](Dependency-Injection.md) -- Convention-based assembly scanning internals

### Module Internals

- [Auth](Auth.md) -- Middleware pipelines, JWT internals, adding new auth types
- [Repository](Repository.md) -- Base repository internals, entity map discovery
- [Validation](Validation.md) -- Validation pipeline, scanning, integration points
- [Exceptions](Exceptions.md) -- Middleware switch logic, response format
- [API Client](API-Client.md) -- Request building, HttpClient lifecycle
- [Mapper](Mapper.md) -- Runtime resolution, assembly scanning
- [Sort and Page](Sort-and-Page.md) -- Dynamic sorting, pagination calculation
