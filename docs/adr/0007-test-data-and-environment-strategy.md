# ADR-0007: Test Data and Environment Strategy

- Status: Accepted
- Date: 2026-06-09
- Trace ID: TRC-ADR-0007

## Context

FlowOS has no reusable strategy for generating test or demo data, and no defined
non-production environment beyond local development.

Current state:

- The only runtime seeder is `DevAdminSeeder` (`src/Web/FlowOS.Web/Account/`), invoked in
  Development/Container. It creates a single `StudioOwner` role + user and **does not even
  create a tenant** — the real studio provisioning path is `ProvisionStudioForUserAsync`
  in `AccountEndpoints`.
- There is no demo/sample dataset anywhere.
- Tests construct data ad-hoc: domain unit tests call aggregate factories directly
  (`Aggregate.Create(...)`, `Id.New()`); application tests use file-scoped in-memory
  `Fake*Repository` classes; component tests build DTOs by hand. There are no shared
  builders/object-mothers.
- Integration tests use Testcontainers (`postgres:16-alpine`) only for migration smoke;
  there is no fast DB-reset mechanism, so stateful integration tests are costly to isolate.
- No faker/data library is referenced (no Bogus, AutoFixture, Respawn).
- There is **no** `Directory.Packages.props`; NuGet versions are hard-coded per `.csproj`.
- `compose.yaml` runs `web` + `db` with `ASPNETCORE_ENVIRONMENT=Development` hard-wired,
  even in the container image. `docs/architecture/deployment.md` names Local/Staging/
  Production but is thin and aspirational.

As we begin validating many pages and scenarios (Content Hub, Booking, Memberships,
Gamification, Learning Paths, …), we need **reproducible, tenant-aware, scenario-based
data** that seeds into dev/demo environments and is reused across automated tests — without
violating the architecture rule that aggregates own all invariants and the application
layer must not bypass domain logic.

## Decision

### 1. Seed through the domain — never raw SQL

All seeding and shared test-data construction provisions data through **aggregate
factories / application commands + repositories**. Direct `INSERT`/EF writes that bypass
aggregates are forbidden for any persistent seed, so seeded data honours every invariant
and raises the same domain events as real usage. (Throwaway one-off probes during manual
verification are exempt; persistent seeders are not.)

### 2. Three distinct test-data layers (do not conflate)

| Layer | Approach | Library |
|---|---|---|
| Domain / unit tests | Direct factories + optional shared **builders/object-mothers**; deterministic | none / TestKit builders |
| Integration tests | Seed via repositories; reset DB between classes with **Respawn** | Respawn |
| Demo / dev / volume data | Scenario seeders + **Bogus** for realistic & bulk values | Bogus |

Domain unit tests **stay deterministic** — Bogus randomness must not drive domain
assertions.

### 3. Adopt Bogus (realistic/volume data) and Respawn (integration reset)

- **Bogus** (MIT) — de-facto .NET faker. Used for demo + bulk data and to back TestKit
  generators. Locale support (`en`/`ru`/`uk`) and a fixed `Randomizer.Seed` give
  reproducible datasets. Bogus generates DTOs / command inputs, which are fed to domain
  factories — it never touches private aggregate state.
- **Respawn** (MIT) — fast Postgres reset between integration test classes, replacing
  container recreation for state isolation.

### 4. Central package management as prerequisite

Introduce `Directory.Packages.props` (`ManagePackageVersionsCentrally`) and pin all
versions centrally **before** adding Bogus/Respawn, per the repo convention to centralize
dependency/build config in `.props`/`.targets`.

### 5. `FlowOS.Tests.TestKit` shared project

A test-only project holding builders/object-mothers, Bogus generators, and a Respawn
helper, consumed by test projects (never by `src/`). Existing file-scoped fakes migrate
onto it incrementally.

### 6. Scenario-based seeding subsystem in the host

A seeding subsystem in `src/Web/FlowOS.Web/Seeding/` — the composition root is the only
layer permitted to span modules, like the existing cross-module adapters:

- `ISeedScenario` — one named, **idempotent** setup (e.g. `SoloStudio`, `BusyStudio`,
  `ContentHubShowcase`, `MultiTenant`), keyed on a deterministic marker (e.g. a well-known
  tenant slug) so re-runs do not duplicate.
- `SeedRunner` — selects scenarios by an `FLOWOS_SEED_PROFILE` switch
  (`off` / `dev-rich` / `demo` / `multi-tenant`) and enforces a **hard Production guard**
  (throws if the environment is Production).
- Runs at startup after migrations, alongside `DevAdminSeeder`.

### 7. Environment matrix

| Environment | DB | Seeding |
|---|---|---|
| Local dev | compose volume | `DevAdminSeeder` + optional `FLOWOS_SEED_PROFILE=dev-rich` |
| CI / integration | ephemeral Testcontainers | TestKit builders + Respawn reset |
| **Demo** | own stand | `ASPNETCORE_ENVIRONMENT=Demo` + `FLOWOS_SEED_PROFILE=demo`, via `compose.demo.yaml` overlay + PowerShell reset-&-reseed |
| Staging | prod-like | Default intent: no synthetic seed (or a single smoke tenant); migration validation. **Temporary exception (#1801):** `compose.staging.yaml` sets `FLOWOS_SEED_PROFILE=demo` so staging carries the demo studios for stakeholder demos until a dedicated demo stand exists — revert to no-seed once the demo moves off staging. Production stays hard-disabled regardless (`SeedRunner` throws). |
| Production | live | seeding **hard-disabled** |

### 8. Stand states: a catalogue, reset by generation, take by one agent (amendment, 2026-11-20, FlowOS#11048)

Seeding by scenario kept a stand alive but not honest: a scenario skips when its space exists, so a state is never rebuilt; data for a manual check is added by hand and its derived rows (action items, outbox, disclosures) outlive it; and nothing says which states exist, so a bug found on prod could not be reproduced on staging (FlowOS#11044, the phones of one studio). This amendment adds three rules on top of sections 1 and 6, which stay as they are.

1. **A stand state is a named unit: role × state.** The catalogue (`src/Web/FlowOS.Web/Seeding/StandCatalog.cs`) names every state, says which role walks it, lists the scenarios that provide its data and the spaces and accounts those scenarios own. Every scenario is in exactly one state, or is named cross-cutting with its reason; `StandCatalogTests` fails when one is not. A state whose data does not exist yet is declared with the layer that builds it and is not taken or reset until then. Dates in states are relative to today, read from the clock the host was built with (`SeedClock`), never from a literal year or a direct wall-clock read.
2. **Reset is a new generation, never a delete.** A reset ARCHIVES the current generation — its spaces get tombstone slugs and are deactivated, its accounts give up their keys and sessions — and runs the state's unchanged scenarios again, so the fresh generation takes the same names (owner's choice of 20.11 over a generation suffix on every name: credentials, slugs and help texts stay valid). The archived generation is purged on a schedule by a worker that also removes the derived rows (the purge is layer 3 of #11048). There is no point delete in the database. It exists on staging and demo only, behind a signed door that is not registered in Production. Built in layer 2: `StandStateReset`, `StandStateArchiveTests`.
3. **A state is taken by one agent, atomically, and only its holder resets it.** The lock lives in the daemon, like `TakenBy`, so another agent is refused by the machine and not by the chat; a session may also have a temporary state of its own. (flowos-ops#2902.)

**No SQL `INSERT` or `UPDATE` on staging**, and none for a "throwaway" check: a state to verify on comes from the catalogue or from the app's own commands. A read-only `SELECT` stays fine. The reason and the measured case are in `.claude/rules/learned-gotchas.md`; the rule itself is in `AGENTS.md` → *Production* (owner `core-edit:ok`, 2026-11-20).

## Considered Options

| Option | Verdict |
|---|---|
| **Bogus** for fake data | **Accepted** — MIT, standard, locales, deterministic seed, composable `Faker<T>` |
| AutoFixture | Rejected as primary — strong for anonymous SUT inputs but awkward for domain factories with invariants; Bogus gives more readable, locale-aware realistic data |
| Hand-rolled builders only | Partially adopted — builders/object-mothers stay for domain tests; Bogus complements them for realistic/bulk data |
| **Respawn** for integration reset | **Accepted** — MIT, fast checkpoint/reset vs container recreation |
| Recreate container per test | Rejected — far slower; keep Testcontainers for lifetime, Respawn for per-test reset |
| Raw-SQL / EF seed scripts | Rejected — bypasses aggregates and domain events; violates architecture rules |
| Shared long-lived demo DB without reset | Rejected — demos drift; require deterministic reset-&-reseed |
| No central package management | Rejected — adding shared deps without CPM spreads versions across csproj |

## Consequences

Positive:

- Reproducible, tenant-isolated datasets for every page/scenario, seeded faithfully
  through the domain.
- Integration tests isolate state in milliseconds (Respawn) instead of recreating containers.
- A reset-&-reseed Demo environment gives stable, deterministic walkthroughs and screenshots.
- Versions pinned once via CPM; shared TestKit removes duplicated fakes over time.

Trade-offs / costs:

- New dependencies (Bogus, Respawn) and a new test project to maintain.
- A one-time CPM migration touches every `.csproj`.
- Scenario seeders must be kept in step with domain changes (mitigated by seeding through
  the same factories/commands the app uses — they break loudly if contracts change).
- Discipline required to keep Bogus out of domain unit-test assertions.

## Rollback / Revisit Criteria

Revisit if:

- Bogus/Respawn become unmaintained or licensing changes away from permissive.
- Seeding through the domain proves too slow for large volume sets — then add a clearly
  isolated, explicitly-marked bulk path (still never in Production).
- A managed ephemeral-environment platform is adopted that subsumes the Demo overlay.
- CPM causes resolution conflicts that outweigh its benefit (unlikely).

## Related Documents

- Epic #708 — Test data & environment strategy (implements this ADR)
- `docs/architecture/deployment.md` — environment topology (to be extended with Demo)
- `docs/process/test-data-and-environments.md` — operational guide (to be authored)
- `src/Web/FlowOS.Web/Account/DevAdminSeeder.cs` — existing minimal seeder
- `docs/adr/0002-use-shared-postgresql-with-tenantid-isolation.md` — tenant isolation model
- `docs/adr/README.md` — ADR index
