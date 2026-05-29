# .NET / ASP.NET Core for FlowOS

## Baseline
- .NET 10 LTS
- ASP.NET Core + Blazor Web App
- EF Core + Npgsql + PostgreSQL

## Coding standards highlights
- Strong module boundaries.
- Constants over repeated literals.
- Enums for bounded states.
- Typed options + reloadOnChange for dynamic settings.
- Centralize versions/settings via Directory.Packages.props + Directory.Build.props/targets.

## Testing
- Isolation-first testability.
- Use NSubstitute, not Moq.

## Official docs
- https://learn.microsoft.com/aspnet/core/
- https://learn.microsoft.com/ef/core/
- https://learn.microsoft.com/dotnet/core/
