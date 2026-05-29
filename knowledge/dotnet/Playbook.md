# .NET / ASP.NET Core Playbook (FlowOS)

## Stack baseline
- .NET 10 LTS
- ASP.NET Core + Blazor Web App
- EF Core + PostgreSQL (Npgsql)

## Architecture defaults
- Modular monolith
- Feature/module-based code organization
- Event-driven cross-module integration

## Coding defaults
- Constants over repeated literals
- Enums for bounded states
- Options pattern for settings
- Central package/build config via `Directory.Packages.props` + `Directory.Build.props/targets`

## Testability defaults
- Isolation-friendly code
- Dependency abstractions for infrastructure boundaries
- NSubstitute for test doubles (no Moq)

## API defaults
- REST/JSON + OpenAPI
- Structured error contract + localization (uk-UA required)

## Multi-tenant defaults
- `TenantId` on tenant-owned entities
- Tenant-scoped queries by default
