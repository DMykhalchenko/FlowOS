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

## How the move is delivered

One issue (#11377), a stack of pull requests, each green on its own and each lowering the baseline: layer 1 is this page, the ratchet and
the snapshot; the later layers move the registrations by area, largest first (Notifications, then Scheduling with Leasing, Booking and
Attendance, then Payments with Billing and Memberships, then Platform with Account, Privacy and Seeding, then Relationships, Practitioner,
Conversations and Telegram, then Feed and the rest, and last the host-wide ones — options, HTTP clients, workers — that belong to no module).
