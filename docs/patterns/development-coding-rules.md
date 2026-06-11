# Development Coding Rules

Trace ID: TRC-PATTERN-DEV-RULES-001

## Constants Over Magic Values

- prefer constants for repeated strings and repeated primitive values
- avoid duplicating literals across handlers, services, and UI layers
- keep constants close to owning module/domain when possible

## Enums Over Free-Form Values

- prefer enums for bounded sets of states, types, and categories
- avoid string-based state modeling when values are known and finite
- map enums explicitly at boundaries (API, persistence, integrations)

## Configuration and Options Reload

- prefer strongly typed settings via `IOptions<T>`, `IOptionsSnapshot<T>`, or `IOptionsMonitor<T>`
- for runtime-changeable settings, configure providers with `reloadOnChange: true`
- use `IOptionsMonitor<T>` for singleton/background components that must react to settings updates
- use `IOptionsSnapshot<T>` for request-scoped reads in web flows
- keep module hot reload optional for now; configuration reload for settings is preferred and should be designed in

## Testability by Design

- design code to run in isolated tests without external side effects by default
- depend on abstractions for infrastructure boundaries
- avoid static/global state in business logic paths
- for mocks/substitutes, use `NSubstitute`; do not use `Moq`

## .props and .targets Usage

- prefer centralized build and dependency settings via `.props` and `.targets`
- store package versions centrally (for example with `Directory.Packages.props`)
- keep shared MSBuild defaults in `Directory.Build.props`
- keep cross-cutting build targets/checks in `Directory.Build.targets`
- avoid duplicating package versions and repeated build settings in individual `.csproj` files

## Automation Scripts

- prefer PowerShell for project automation scripts by default
- keep scripts explicit, readable, and safe for local/devops usage
- use alternatives only when there is a clear technical reason

## General Intent

These rules reduce typo risk, improve refactoring safety, and make business intent clearer.
