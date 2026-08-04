# Test Data & Environments

Trace ID: TRC-PROC-TEST-DATA-001


How FlowOS generates test/demo data, per **[ADR-0007](../architecture/adr/0007-test-data-and-environment-strategy.md)**.
(Path note: ADR-0007 lives in `docs/adr/`.)

## Three layers (don't conflate)

| Layer | Approach |
|---|---|
| Domain / unit tests | Direct factories + builders (`FlowOS.Tests.TestKit`), deterministic — **no Bogus randomness in assertions**. |
| Integration tests | Seed via repositories; reset between classes with `RespawnHelper` (Respawn). |
| Demo / dev / volume | Scenario seeding (below) + Bogus for realistic, reproducible data. |

`FlowOS.Tests.TestKit` (`tests/FlowOS.Tests.TestKit`) holds the shared builders, `FakeData`
(Bogus, seeded), `RespawnHelper`, and shared fakes.

## Scenario seeding (`FLOWOS_SEED_PROFILE`)

Seeding lives in the host: `src/Web/FlowOS.Web/Seeding/`. At startup (after migrations) the
`SeedRunner` reads `FLOWOS_SEED_PROFILE` and runs the selected scenarios. Each scenario provisions
**through application commands / domain factories + repositories — never raw SQL** — and is
**idempotent** (skips if its marker already exists, e.g. a well-known tenant slug).

**Production guard:** seeding is hard-disabled in Production — a profile selecting scenarios in a
Production environment throws at startup (fail loudly, never seed prod).

### Profiles → scenarios

| `FLOWOS_SEED_PROFILE` | Scenarios |
|---|---|
| (unset) / `off` / unknown | none |
| `dev-rich`, `demo` | `content-hub-showcase`, the eight `demo-*` S1–S8 verification scenarios, and `demo-studios-with-schedule` |
| `multi-tenant` | `content-hub-showcase` |

The authoritative profile → scenario list lives in `src/Web/FlowOS.Web/Seeding/SeedProfile.cs` (unit-tested); scenarios are registered in `Program.cs`.

### Scenarios

| Name | Provisions |
|---|---|
| `content-hub-showcase` | A "Demo Studio" tenant (`demo-studio`) + a few published Content Hub pages (Bogus content). Idempotent on the tenant slug. |
| `demo-teacher-*`, `demo-host-*`, `demo-student-*` (S1–S8) | One tenant per verification scenario (`demo-s1`…`demo-s8`) with the exact actors/trust state each S-walkthrough needs, plus a single fixed-offset slot. See `docs/product/verification-scenarios-and-quality-matrix.md` (TRC-VERIFY-SCENARIOS-001). |
| `demo-studios-with-schedule` | **Four** fully-configured studios (`demo-flow-kyiv`, `demo-prana-lviv`, `demo-sunrise-odesa`, `demo-lotus-dnipro`) — each with a host/practitioner, disciplines, a hall, an instructor, and a **month (~35 days)** of booking-open slots generated from `RecurringSchedule` templates (≈15–21 slots/studio). The believable demo stack (#1801). Idempotent per studio slug. |

### Run it

```sh
# local stack with demo data
FLOWOS_SEED_PROFILE=demo ./dev.ps1 local-up
# or via compose: set FLOWOS_SEED_PROFILE in the host .env (staging defaults to demo)
```

For a dedicated, reproducible demo stack (web `:8081`, isolated DB volume) use the demo overlay —
`./dev.ps1 demo-up` / `demo-reset` / `demo-down` (compose file now in `flowos-ops/deploy/flowos/demo/compose.yaml`,
flowos-ops#909; `FLOWOS_SEED_PROFILE=demo`).
`demo-reset` drops the volume and reseeds from scratch; the fixed Bogus seed makes it deterministic.
See [deployment → Demo](../architecture/deployment.md#demo).

### Add a scenario

1. Implement `ISeedScenario` in `src/Web/FlowOS.Web/Seeding/` (idempotent; provision via
   repositories/commands, not SQL; use `Bogus` for realistic values with a fixed `Randomizer` seed).
2. Register it: `builder.Services.AddScoped<ISeedScenario, YourScenario>();`.
3. Add its name to the relevant profile in `SeedProfile.ScenariosFor`.
4. Add a unit test (idempotency / selection) and, if it touches persistence, an integration test.
