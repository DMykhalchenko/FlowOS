# Demo Environment — Bogus scenario seeders (Prompt 1 of 2)

Trace ID: TRC-AI-PROMPT-DEMOSEED-001

## Purpose

Adapt the demo environment so it seeds the **role-based verification scenarios**, not just the
existing `ContentHubShowcase`. Implement each scenario's START STATE as an `ISeedScenario`, seeded
**through the domain** (ADR-0007), with **Bogus** for realistic values, under
`FLOWOS_SEED_PROFILE=demo`. This is the data foundation for Prompt 2 (verification). Paste into a
Claude Code session.

This run MAY write code (it is an implementation task, unlike the design prompt). It follows the staged
pattern: discovery → plan → implement, one scenario at a time, with stop points.

---

## Read first

```
docs/product/verification-scenarios-and-quality-matrix.md  TRC-VERIFY-SCENARIOS-001 ← the scenario set
docs/product/customer-journey-map.md                       TRC-CJM-001              ← the 5-stage spine
docs/adr/0007-test-data-and-environment-strategy.md        TRC-ADR-0007            ← HOW to seed
docs/product/trust-mutability-three-contributions.md       TRC-TRUST-3CONTRIB-001  ← 3-contribution gate (S5)
docs/product/role-as-activated-facet-ux-entry.md           TRC-ROLE-FACET-UX-001   ← facets (S6)
```

Real code to ground against:
```
src/Web/FlowOS.Web/Seeding/                      ISeedScenario, SeedRunner (existing subsystem)
src/Web/FlowOS.Web/Account/DevAdminSeeder.cs     existing minimal seeder
compose.demo.yaml + ./dev.ps1 demo-up/demo-reset/demo-down   the demo stand
```

## The scenarios to seed (start states)

From TRC-VERIFY-SCENARIOS-001 — each row is one `ISeedScenario`. Seed the START STATE each scenario's
Actor+Intent needs so that its Consequences are reachable in Prompt 2:

- S1 Учень(new)/Перший контакт — a fresh unverified student identity (no history) + discoverable
  teacher/space to land on.
- S2 Учень(new)/Перше бронювання — a student + an open, bookable class slot (verification gate ahead).
- S3 Учень(returning)/Повернення — a student WITH attendance history + accumulated light, their
  teachers, upcoming events (so the feed-path has a "next step").
- S4 Учитель/Активація — a teacher identity ready to complete a profile + publish a first slot.
- S5 Учитель/Постійний цикл — a teacher + host + student set up so the 3-contribution gate can be
  exercised (Умови·Знання·Допитливість present vs absent); mastery +1 always; trust frozen below three.
- S6 Учитель→Хост/Перехід — a teacher identity that can activate the Host facet (same identity).
- S7 Хост/Активація — a host identity ready to describe a space + publish slots.
- S8 Хост/Заповнення — a host with a published slot + a practitioner who can claim it.

(Confirm/trim with the owner if discovery shows a scenario is unreachable with current domain APIs.)

## STOP POINTS

1. **Discovery** — report the existing seeding subsystem and what each scenario needs. STOP.
2. **Plan** — list the `ISeedScenario`s to add + the domain factories/commands each will call. STOP.
3. **Implement** — one scenario at a time; each idempotent, deterministic, seeded through the domain.

## PHASE 1 — Discovery (report)

1. `ISeedScenario` + `SeedRunner`: the contract, how scenarios register, how `FLOWOS_SEED_PROFILE`
   selects them, the Production guard, the idempotency marker (well-known tenant slug). Report the
   existing `ContentHubShowcase` (and `SoloStudio`/`BusyStudio`/`MultiTenant` if present) as patterns.
2. The domain factories / application commands each scenario must call to create: tenants, identities
   + facet activation, disciplines/у-сін, schedule slots, bookings, act occurrences + presence + seal,
   trust signals, memberships, payments. Map each scenario's start state to the real commands.
3. Bogus usage today (locales en/ru/uk, fixed `Randomizer.Seed`); where TestKit generators live.
4. The verification gate (verified contact) — how a seeded identity is marked verified vs unverified
   (S1 needs unverified; S2/S4/S7 need the gate crossable).
5. The 3-contribution gate path for S5 (TRC-TRUST-3CONTRIB-001): the act-occurrence + presence + seal
   APIs, how distinct contribution NATURES are recorded, how mastery +1 emits regardless.

Report, then STOP.

## PHASE 2 — Plan (no code yet)

- One `ISeedScenario` per scenario (S1–S8), each idempotent on a deterministic marker (well-known
  tenant slug per scenario, e.g. `demo-student-firstcontact`).
- For each: the exact domain factories/commands it calls, the Bogus-generated realistic values (names,
  contacts in uk/ru), and the resulting observable Consequences.
- Keep them seeded THROUGH the domain (no raw SQL / EF writes bypassing aggregates — ADR-0007 §1).
- Register them under `FLOWOS_SEED_PROFILE=demo`; keep the Production hard-guard.
- Respect hard rules: composition root (Seeding/) is the only cross-module layer; no business logic in
  the seeder that belongs in the domain; aggregates own invariants; ITenantOwned everywhere.

Plan, then STOP for approval.

## PHASE 3 — Implement (one scenario at a time)

- Implement, run `./dev.ps1 demo-reset` to reseed, confirm the scenario's Consequences exist.
- Each scenario independently approvable; stop after each for review.
- Tests: scenario seeders are demo data, but any NEW domain behaviour they surface still needs a unit
  test before the PR (hard rule). Run `./dev.ps1 fast` before committing; never `--no-verify`.
- Issues/PRs via `flowos issue start` / `flowos issue finish` / `flowos pr open`. PR body per the template.

## Guardrails

- Seed through the domain only (ADR-0007 §1); never raw SQL for persistent seeds.
- Deterministic + idempotent (fixed Bogus seed; re-run must not duplicate).
- Production guard stays; demo profile only.
- Don't invent domain APIs — if a scenario needs a command that doesn't exist, report it as a gap (it
  may be a real backlog item), don't bypass the domain to fake it.
- This prompt prepares DATA. The walk-through + quality grading is Prompt 2 (TRC-AI-PROMPT-VERIFY-001).
