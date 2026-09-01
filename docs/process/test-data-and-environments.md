# Test Data & Environments

Trace ID: TRC-PROC-TEST-DATA-001


How FlowOS generates test/demo data, per **[ADR-0007](../adr/0007-test-data-and-environment-strategy.md)**.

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
| (unset) / `off` | none — the deliberate answer, and silent |
| anything else unrecognised | **the boot throws** `seed.unknown_profile` (flowos-ops#1085) |
| `dev-rich`, `demo` | `content-hub-showcase`, the eight `demo-*` S1–S8 verification scenarios, and `demo-studios-with-schedule` |
| `multi-tenant` | `content-hub-showcase` |

The authoritative profile → scenario list lives in `src/Web/FlowOS.Web/Seeding/SeedProfile.cs` (unit-tested); scenarios are registered in `Program.cs`.

**A misspelt profile is not "seed nothing".** Until flowos-ops#1085 an unrecognised value selected the
empty list exactly like a deliberate `off`, so `referance` in a `.env` produced a boot that seeded
nothing and looked perfect. `SeedRunner` now throws on a value it does not know, and logs one line per
boot naming the active profile and the scenarios it selected — the state that was invisible when
staging spent months on the wrong profile with every surface green. `off`, empty and unset are
recognised and stay silent, which is why production (which sets nothing) cannot fail this way.

### Scenarios

| Name | Provisions |
|---|---|
| `content-hub-showcase` | A "Demo Studio" tenant (`demo-studio`) + a few published Content Hub pages (Bogus content). Idempotent on the tenant slug. |
| `demo-teacher-*`, `demo-host-*`, `demo-student-*` (S1–S8) | One tenant per verification scenario (`demo-s1`…`demo-s8`) with the exact actors/trust state each S-walkthrough needs, plus a single fixed-offset slot. See `docs/product/verification-scenarios-and-quality-matrix.md` (TRC-VERIFY-SCENARIOS-001). |
| `demo-studios-with-schedule` | **Four** fully-configured studios (`demo-flow-kyiv`, `demo-prana-lviv`, `demo-sunrise-odesa`, `demo-lotus-dnipro`) — each with a host/practitioner, disciplines, a hall, an instructor, and a **month (~35 days)** of booking-open slots generated from `RecurringSchedule` templates (≈15–21 slots/studio). The believable demo stack (#1801). Idempotent per studio slug. |

### Run it

```sh
# local stack with demo data
FLOWOS_SEED_PROFILE=demo pwsh ./dev.ps1 local-up
# or via compose: set FLOWOS_SEED_PROFILE in the host .env (staging runs `reference`, not `demo`)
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

## The reference tenant's own facts live in configuration, not in the repository

`SyntezStudioFacts.cs` holds only the studio's page STRUCTURE (which pages, which blocks, in which
order). The studio's actual facts — its host's name, address, telephone, her biography, and the price
list — are a real third party's personal and commercial data, and #4871 moved them out of tracked
source into `ReferenceTenantOptions`, bound from the `Studios:ReferenceTenant` config section (same
pattern as `Pricing:Merchant`, #4872). `reference-syntez` seeding and `SyntezProductionProvisioner`
both read the facts from there and throw a loud, specific `syntez.reference_tenant_fact_missing:*`
error if invoked unconfigured — deliberately not a placeholder, since a placeholder would end up as a
person's name on a public page. Deployment secrets carry the real values (flowos-ops#1567 tracks
provisioning them for staging/prod); nothing else needs `Studios:ReferenceTenant` set, because both
callers are opt-in (the `reference` seed profile, or `SyntezProductionProvisioner`'s own env-var gate).

## The reference tenant answers on two slugs, and only one of them is current

Until #3898 this tenant's slug was `sintez` — a transliteration of a studio written `Syntez`
everywhere else in the project. It is `syntez` now, and the rename applies itself: the seed renames
any tenant still on the old slug through the aggregate on the next boot (`ReferenceSyntezScenario`
→ `AdoptLegacySlugAsync`), so no environment needs a hand-written `UPDATE`, staging included.

The old addresses are the ones printed in the studio's Instagram and Facebook bios, so they are not
allowed to break: `PublicSurfaceExistenceMiddleware` answers `/s/sintez…` and `/pages/sintez/…`
with a **301** to the same path under `syntez` (deep segments and query string carried through, so a
booking return URL from a checkout started before the rename still lands). It answers only while
**no tenant holds** the old slug *and* one holds the new — so it can never redirect away from a live
studio, and never into a 404 on the databases that seed no reference tenant at all (`demo`,
`dev-rich`). That gate is also why it needs no ordering against the rename above. The response
carries a one-day `Cache-Control`: a 301 is otherwise cached forever, and no revert reaches a client
that stored it. Use `syntez` in anything new; the redirect is for
links already published outside the app, not a second name for the tenant.

## Never QA-click through the `syntez` tenant

Staging runs `FLOWOS_SEED_PROFILE=reference`, which seeds **two** tenants — `syntez` («Синтез»/its founder) and `demo-stand` (`SeedProfile.cs`: `"reference" => ["reference-syntez",
"demo-bookable-stand"]`). The stand was added deliberately by #3667, so a client path could be walked
at all; the guidance below to click-test on `demo-stand` depends on it. `syntez` itself is
deliberately seeded with **no schedule**: the reference studio's own
public page (`/s/syntez/classes`) is the эталон of what a real studio's history looks like, and its
owner is meant to author it, not us. Anything a human or agent books, pays for, or schedules against
`syntez` by hand stays there **forever** — there is no reset scenario for it — and becomes visible on
its public page to any anonymous visitor, indistinguishable from real studio history (FlowOS#3748: a
manual payment QA pass on `syntez` left «тестова оплата #3387», a class named «вівторок» sitting on a
Sunday, and 100 ₴ prices nowhere near the confirmed price list, live on the public calendar for over a
week before anyone noticed and the reference tenant's own history was contaminated).

**Do all manual UI/e2e click-through testing — bookings, payments, schedule changes — against
`demo-stand`** (`/s/demo-stand`, host `stand.host@demo.flowos.ua` / `Demo!Stand#2026`), the tenant
built for exactly this (#3667): its classes are topped up from *today* on every boot, so it never ages
out and there is nothing to clean up afterward. If a check genuinely requires the reference tenant
itself (verifying `syntez`-specific behavior), delete whatever you created immediately after — via the
app's own cancel/delete actions, not raw SQL — and say so in the PR's Validation section.

### The tenant list is NOT evidence of the active profile (#3937)

Staging today answers on 17 tenants — `demo-s1`…`demo-s10`, `demo-studio`, `demo-flow-kyiv`,
`demo-lotus-dnipro`, `demo-prana-lviv`, `demo-sunrise-odesa` — none of which the `reference` profile
seeds. They are **residue** from an earlier run under `demo`, in a database that was never dropped:
seeding is additive, and nothing removes a tenant a previous profile created.

So a tenant answering on staging tells you it was seeded there *at some point*, not which profile runs
*now*. Read the profile from the container, which is the only thing that answers the question asked:

```sh
ssh flowos 'podman exec flowos_web_1 printenv | grep SEED'   # -> FLOWOS_SEED_PROFILE=reference
```

This paragraph exists because the earlier wording stated a tenant *count* as the profile's signature,
and on 2026-08-11 a session reasoned from the live tenant list — soundly measured, with a correct
control ruling out a soft-404 — to the conclusion that staging runs `demo`. It does not. Correcting
the count alone would have left the trap: the measurement was fine, the *subject* of it was not the
one the question was about.

### One thing `demo-stand` cannot walk: a completed online payment (#3881)

Its LiqPay connection is a **declared placeholder** (`LiqPayCredential.Placeholder`), and the checkout
refuses on the marker with «це демонстраційний простір». That is not lost coverage — the checkout was
never completable there. Before #3881 the same walk ended one step later and one domain further away:
the form POSTed and **LiqPay** answered `public_key_not_found` on `liqpay.ua`. The refusal moved into
the app; the payment was never possible either way.

So the walk that IS covered on `demo-stand` is everything up to and including the pay choice, plus the
refusal itself. To exercise a real hosted checkout, callback and resume (#3637), connect **your own
LiqPay sandbox keys** to a demo tenant in `/admin/settings?active=payments` — the seed replaces only
the exact placeholder string it wrote, so keys you connect by hand survive every subsequent boot.
Never do this on `syntez`.
