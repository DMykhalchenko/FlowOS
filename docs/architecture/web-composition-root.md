# Web composition root

Trace ID: TRC-ARCH-WEB-COMPOSITION-001

`src/Web/FlowOS.Web/Program.cs` is the composition root of the host. It was 2167 lines on 2026-11-24, 794 of them `builder.Services.Add…`
registrations, and almost every pull request edited it — so each one conflicted or fell «behind main» over a line it did not care about
(#11377). This page is the convention that keeps it small.

## The convention

- **One `Add<Module>Web()` extension per area**, an `IServiceCollection` extension method in a file named `<Module>WebExtensions.cs`
  next to that area's Web code (`src/Web/FlowOS.Web/<Module>/`). It is the same shape as `ObservabilityExtensions`,
  `LocalizationExtensions` and `SecurityExtensions`. It takes `IConfiguration` only when it binds options.
- **Program.cs is the ordered list of those calls plus the pipeline** (middleware, endpoint mapping, startup work). A registration of
  a module's Web type is never written there.
- **A new registration goes into the extension of its module.** A module Application or Infrastructure layer keeps its own
  `Add<Module>Infrastructure()`; the Web extension is for what only the host can compose (Web adapters, workers, options bound from
  host configuration, a registration that composes two modules, which module projects must not reference each other to do).
- **What moves is a registration, not its meaning.** Lifetime, service type and implementation do not change, and neither does the
  order among registrations of the SAME service type (a consumer of `IEnumerable<T>` sees that order; a «last one wins» consumer
  sees the last). The order between different service types is not observable.

## The ratchet

`ProgramCompositionRootRatchetGuardTests` (`tests/Architecture`) counts, over the code lines of Program.cs, the lines and the
statements that reach into `builder.Services`, against `Baselines/program-cs-composition.txt`. Both may only shrink: a PR that adds a
direct registration fails, a PR that moves some out lowers the baseline in the same change (the test asks for it once the code is 25
below the baseline).

## Proving a move changes nothing

`ServiceDescriptorSnapshotTests` writes what the real host registers when `FLOWOS_DUMP_SERVICE_DESCRIPTORS=<path>` is set — one line
per descriptor, grouped by service type, registration order kept inside a group, factories written as `factory`:

```bash
FLOWOS_DUMP_SERVICE_DESCRIPTORS=/tmp/before.txt dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter FullyQualifiedName~ServiceDescriptorSnapshot
# ... move the registrations ...
FLOWOS_DUMP_SERVICE_DESCRIPTORS=/tmp/after.txt dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter FullyQualifiedName~ServiceDescriptorSnapshot
diff /tmp/before.txt /tmp/after.txt
```

An empty diff is the evidence a layer of the move is behaviour-neutral; the PR body says so. The first two lines of the file are the
descriptor count and the count per lifetime.

## Registrations whose order is observable

Four kinds are not moved by area, because their order is something the app does: **outbox handlers** (an event is delivered to its
subscribers in registration order, per event type), **hosted services and heartbeat workers** (started in registration order),
**circuit handlers**, and the modules' own `Add<Module>Infrastructure()` calls, which stay in Program.cs as the ordered list of modules.
They live in `OutboxHandlersWebExtensions`, `WorkersWebExtensions` and `CircuitHandlersWebExtensions`, each in the order it had. The
workers are several methods (`AddWorkersWebPart1…`) called where the original registrations sat, because other registrations of
hosted services (the modules' Infrastructure, the outbox wake, the analytics projection) were interleaved with them; the same is true of
`HostWebExtensions`, the registrations that belong to no module (options, HTTP clients, authentication). A new registration of one of these
kinds goes at the END of its block, and a new worker needs no new part. Statements that name a local of Program.cs
(`cookieSecurePolicy`, `dbContextTypes`) or `builder.Environment` stay in it: they are the host's own decision.

A guard that asks «is X registered» reads `CompositionRootText.Read(repoRoot)` (tests/Architecture): Program.cs plus every
`*WebExtensions.cs`, never Program.cs alone.

## How the move was delivered

One issue (#11377), eight pull requests of a stack, each green on its own and each lowering the baseline: the ratchet, the snapshot and this
page; then Notifications; Scheduling, Leasing, Booking and Attendance; Payments, Billing and Memberships; Platform, Account, Privacy and
Seeding; Relationships, Practitioner, Conversations and Telegram; Feed, Components and the smaller areas; last the ordered blocks and
the host-wide registrations. Program.cs went from 2426 lines (995 `builder.Services` statements) to 815 (81), and the descriptor
snapshot was identical after every layer.
