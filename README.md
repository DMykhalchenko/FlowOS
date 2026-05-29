# FlowOS

FlowOS is a modular .NET platform for yoga studios and wellness businesses.

## Repository Status

This repository is currently in pre-scaffold architecture phase: documentation-first, with implementation to follow.

## Core References

- [Architecture overview](docs/architecture/architecture.md)
- [Canonical stack](docs/architecture/stack.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Module boundaries](docs/architecture/module-boundaries.md)
- [Security model](docs/architecture/security.md)
- [Tenant strategy](docs/architecture/tenant-strategy.md)
- [Testing strategy](docs/architecture/testing-strategy.md)

## Working Rules

- Read and follow [AGENTS.md](AGENTS.md) before making changes.
- Keep module boundaries explicit and tenant-aware by default.
- Prefer event-driven module interaction over direct coupling.

## License

Licensed under the Apache License, Version 2.0. See [LICENSE](LICENSE).
