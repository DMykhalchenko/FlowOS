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
| `dev-rich`, `demo` | `content-hub-showcase`, the eight `demo-*` S1–S8 verification scenarios, `demo-studios-with-schedule`, and — since #6764 — `demo-collaboration`, `demo-hoteling`, `demo-learning-plans`, `demo-solo-teacher`, `demo-teacher-students`, `demo-studio-clients` (see below) |
| `multi-tenant` | `content-hub-showcase` |
| `reference` (staging) | `reference-syntez` (fail-fast), `demo-bookable-stand`, `demo-syntez-ad` (below), and the six practitioner-platform scenarios below — #6764 added those so a staging walk-through reaches collaborations, leases, plans and the studio-less teacher |

#### `demo-syntez-ad` — a staging copy of the «Синтез» page, for screen takes (flowos-marketing#234)

A second tenant `syntez-ad`, `reference` profile only (the street comes from `Studios:ReferenceTenant:StreetAddress`, which the scenario requires — it throws without it). Same name and street as the reference studio, a week of classes (Hatha, Pilates, Stretch, topped up on every boot, one per day-and-hour that has none, never moved), the trial policy on at 300 ₴ («Перше заняття — 300 ₴»), the studio mark, and the public «Шукаю» form at `/s/syntez-ad/шукаю` (needs `Release.Relationships.Seek`, on at staging). Invented teachers as roster rows, no photos of people, no phone, demo prices. Recordings are made on this space and never on production or on `syntez`.

#### Practitioner-platform scenarios (#6764)

Seven scenarios, in both `demo` and `reference`. Five provision their own tenant or account and need nothing from the others; `demo-teacher-students` reads the studio-less teacher that `demo-solo-teacher` creates and throws `seed.solo_teacher_missing` if it is absent. All
accounts use the `@demo.flowos.ua` domain, a phone from `SeedPhones`, and the password `Demo!People#2026`.

| Scenario | Marker | What it seeds |
|---|---|---|
| `demo-collaboration` | tenant `demo-collab` | a studio and four platform teachers in each collaboration state: active, invited by the studio, requested by the teacher, ended (`collaboration_end.schedule_changed`) |
| `demo-hoteling` | tenant `demo-hoteling` | a studio and three renting teachers: a live lease with three classes taught under it and the rent they raised — paid, waived, still owed — a proposed lease, and an ended one |
| `demo-learning-plans` | tenant `demo-plans` | a studio-owned plan with enrolments by CRM client: completed, part-way, withdrawn |
| `demo-solo-teacher` | account `solo.teacher@…` | a teacher with no studio (DEC-147): a venue-less class and a teacher-owned plan (DEC-146 (item 5 is DEC-154's)) with two students enrolled by person |
| `demo-teacher-students` | account `interest.open@…` | for the solo teacher: session-interest requests (open, acknowledged, declined, withdrawn — one student each, the open-request limit is per student) and teacher → student invitations (pending, revoked, accepted) |
| `demo-studio-clients` | tenant `demo-crm` | a studio's clients: unlimited membership, counted membership, inactive, and inactivated-then-reactivated |
| `verification-stand` | tenant `vstand` | #10061 — a studio with one teacher in each collaboration state a board verification measures, **paused included** (by the studio and by the teacher, since `PausedBy` decides who may resume): active, invited, requested, paused ×2, ended. **Test data by construction:** the slug `vstand` and the e-mail domain `vstand.flowos.ua` are its marker, so everything it made is found by those two names; no address, no real phone (its classes are `verification-stand-classes`, same marker). First layer of the verification stand (membership states, cleanup, guarded sign-in and the `+999` SMS code follow in the stack of #10061) |
| `verification-stand-memberships` | clients of tenant `vstand` | #10061 — one client per membership state: active counted, active unlimited, suspended, lapsed (`ValidUntil` in the past — expiry is derived, not stored), and one client with none. Same marker (`vstand.flowos.ua`). A scenario of its own because the stand scenario is create-once on the tenant; it skips on its own marker (a client with the active address) and, with no `vstand` tenant, does nothing |
| `verification-stand-extras` | accounts `vstand.empty@…`, `vstand.solo@…`, `vstand.lastway@…`, `vstand.twoways@…` | #10061 — the two states the staging run of #10039 could not reach: a teacher with **no collaborations** (the empty state of `/practitioner/collaborations`) and a **studio-less teacher with a priced class** (350 ₴, no hall, no tenant), the only slot on which the guest page `/events/{SlotId}/book` draws «350 ₴ · оплата на місці». Same marker (`vstand.flowos.ua`); create-once per account, and the class is topped up when none falls in the next 30 days, as `demo-solo-teacher` does. Measured locally: 0 collaborations for the empty teacher; the slot priced 35000, venueless, tenant-less; its guest page shows the price line **#11879:** `vstand.lastway@vstand.flowos.ua` is a person whose only way in is a Google login — no phone, no password, a student profile — so «Способи входу» offers «Прибрати» on Google and `SignInWays.EnsureCanRemove` refuses it (`sign_in.last_way`) by a real click; every other seeded account holds a confirmed phone, which that screen never removes. Create-once by e-mail; it is not reachable by a password sign-in, only by `stand-session.ps1 -Email vstand.lastway@vstand.flowos.ua` (walked on staging 2026-11-30: «Неможливо відв’язати — це ваш єдиний спосіб входу.»). `vstand.twoways@vstand.flowos.ua` holds Google AND Facebook, no phone, no password: Facebook is removed and read back, then Google is the last way and is refused. |
| `verification-stand-classes` | tenant `vstand` | #10134 — the public schedule of the stand: five upcoming classes at 18:00 studio time over nine days (two paid at 300 ₴, one 350 ₴, one 250 ₴, one free), opened for booking, with the first-class policy on (150 ₴). Same marker (the slug `vstand`), so a reset of the state `stand-verification` archives it; each offset is filled only when no slot starts at that instant, so a re-run changes nothing and the stand tops itself up. With no `vstand` tenant it does nothing. Measured locally: 5 slots after the first boot and 5 after the second; `/s/vstand/classes` shows the day heads, the rows and the chip; the cleanup dry run lists the rows |

**The relations to a class, scenario → account → what is missing (#10657, read from the seed code 2026-11-18; not run on staging).** The conformance pass (#10655) photographs a class detail by the relation of the viewer to the class; the stand holds these today:

| Relation to a class (board) | Account that sees it | Seeded by | Missing |
|---|---|---|---|
| student booked, paid / unpaid / tomorrow (`EventStudent`) | `vstand.student@vstand.flowos.ua` | `VerificationStandStatesScenario` (#10125) | — |
| student in the queue of a full class (`EventQueue`) | `vstand.student` (the one seat is held by `vstand.filler`) | the same, class «Хатха · черга · перевірка», capacity 1 | — |
| student with no booking on an open future class (`EventStudent`, not booked) | `vstand.crowd1…3` — linked clients with visits and no booking on the five classes of `verification-stand-classes` | `…StatesScenario` (crowd), `…ClassesScenario` | name it in the credentials reference; check on staging that none has booked since |
| the class leader in a space she does not host (`EventTeacher`) | `vstand.active` (named teacher of the hall class) | `…StatesScenario`, collaborations of `verification-stand` | — |
| a studio-less teacher with a priced class (venue-less page) | `vstand.solo` | `verification-stand-extras` | a booked and a not-booked student on that class |
| a person who only follows the teacher / space (`EventFollower`) | `vstand.follower@vstand.flowos.ua` | `verification-stand-relations` (#10657): follows `vstand.active` and the space, no booking | — |
| the space owner booked on a class a teacher leads (`EventOwnerBooked`, `EventOwnerBookedStudent`) | the stand host | `verification-stand-relations`: the host is booked on «Хатха · зал і ведуча · перевірка» (led by `vstand.active`) | — |
| an individual class (one seat) and a studio-less class with a student | `vstand.student` (booked on «Хатха · індивідуальне · перевірка»; `vstand.crowd1…3` are not); `vstand.solostudent` (booked on `vstand.solo`'s class; the follower and the crowd are not) | `verification-stand-relations` | — |
| **a class in each state a non-host meets: future, started, closed, cancelled** | future only | `…ClassesScenario`, `…StatesScenario` | **started, closed and cancelled, dated relative to the run** |

Built in #10657 and not yet run on staging (the first staging boot after the merge is the measurement); the last row, classes started / closed / cancelled for a non-host, is still open under #10657. A pass that finds a row absent on staging reopens it.

**What the stand cannot reach yet (found by the staging verification run, #10039).** A priced slot of a **space** that accepts payment on site (the space page, not the studio-less guest page — that one is covered by `verification-stand-extras`); an **unclosed class** and an **empty list**; and removal of the data a pass creates through the product (a guest booking makes an account and a booking outside `vstand`; the reset of `stand-verification` goes by the stand's marker, so it does not reach them). Each is a state or a removal the stand should grow, not a reason to make the data by hand.

**Removing the stand's data.** There is no deletion script any more: `verification-stand-cleanup` (#10061) was retired by D4 of #11048. The data of the verification stand belongs to the catalogue state `stand-verification` (marker: the slug `vstand` and the e-mail domain `@vstand.flowos.ua`) and is removed by a reset to a new generation, which archives the current one under tombstone names, and then by the purge (*The purge and the end of a session state*). Both go through the product's own commands and never through raw SQL, and neither reaches the rows a pass creates outside the marker (a guest's account and booking, above).

**Rent is raised by the real path, not inserted.** `demo-hoteling` creates the classes through
`CreateScheduleSlotHandler` under a live grant, and `RentChargeOnScheduleCreatedHandler` raises the
charge. Both halves run through the outbox, so the seed drains it (`DemoPeople.DrainOutboxAsync`)
between the steps that depend on each other instead of racing the five-second background worker.

**Each new studio has a city, street and coordinates, set on every boot when it has none** (`DemoPeople.EnsureStudioAddressAsync`; Київ ×2 at different streets, Львів, Одеса). The public directory offers a city in its filter only for a listable studio that has one, so a studio provisioned without it adds nothing to the filter, its card or a map (#6805). An address someone set by hand is left alone.

**Seeded accounts are created with a CONFIRMED phone, and `demo-synthetic-phones` (last in every profile) confirms the rest.** #5137 holds an account whose phone is unconfirmed on the security settings until the number is bound through the platform bot; a seeded `+999…` number cannot be bound by anyone, so without this no seeded account could pass the gate on a stand where the bot is configured — staging (#6801). The scenario is scoped by the synthetic `+999` prefix (an unassigned E.164 country code, so it names no person), never by email, and touches no account with a real number. A signed-in person must sign in again after it runs: the confirmed claim is issued at sign-in.

**Each studio's host is on its roster, and re-checked on every boot.** The public studio page lists the studio's `StudioInstructor` rows, so a studio whose host has none reads «Викладачів ще не опубліковано» however many teachers collaborate with it (found on the first staging deploy of #6764). `DemoPeople.EnsureHostOnRosterAsync` creates and links the row and gives the host a face if it has none, which is also how an already-seeded database gets it. Collaborators appear on the roster a few seconds after boot, when the outbox worker handles `CollaborationActivated`; renting teachers are guests of the hall, not staff, and are deliberately not on it.

**`demo-collab`, `demo-learning-plans` and `demo-studio-clients` each carry four free upcoming classes taught by their host, created per start instant on every boot** (`DemoPeople.TopUpStudioClassesAsync`; a class absent at its instant is created, so staging gets them and they do not age out). Free, because a paid class needs a connected payment provider these studios do not have.

**Two of them are topped up on every boot.** `demo-hoteling` (the live renter) and `demo-solo-teacher` get new upcoming classes when fewer than the usual number fall in the next 30 days, because every seeded date is relative to the seed instant and a staging walk-through weeks later would otherwise find an empty schedule (the bookable stand's own rule, #3667). A top-up class raises a new rent charge by the same path. Everything else is create-once and ages: the open session-interest request will expire, and the live lease lapses after 120 days.

**A scenario's marker is written FIRST, so a scenario that throws part-way leaves a half-seeded
database that the next boot will skip.** On a local database, drop it and reseed; do not expect a
re-run to repair it.

Images come from `Seeding/SeedAssets/` and are optional — an absent file seeds the account without a
face. Every file in `SeedAssets/` is CC0 or Public Domain except the studio mark `syntez-logo.png`;
`SeedAssets/ATTRIBUTION.md` names the source of each, and `SeedAssetsAttributionGuardTests` fails on a
file without a row or a seeder naming a file that is not there. A stand that was already seeded keeps
the images it uploaded then: new files reach it only on a database and media reset.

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
| `demo-studios-with-schedule` | **Four** fully-configured studios (`demo-flow-kyiv`, `demo-prana-lviv`, `demo-sunrise-odesa`, `demo-lotus-dnipro`) — each with a host/practitioner, disciplines, a hall, an instructor, and a **month (~35 days)** of booking-open slots created as weekly `CreateSlotSeries` series (≈15–21 slots/studio). The believable demo stack (#1801). Idempotent per studio slug. |

## Stand states — role × state (FlowOS#11048)

A **stand state** is what a person walks to check one thing: a named unit with a role (`host`, `teacher`, `student`, `stand`), a one-line summary, the scenarios that provide its data, and the spaces and accounts those scenarios own. The catalogue is `src/Web/FlowOS.Web/Seeding/StandCatalog.cs`; `StandCatalogTests` holds it (every scenario is in exactly one state or named cross-cutting; every name is real; no two states claim the same space or account; a profile selects nothing the catalogue does not place; no scenario builds a date from a literal year).

| Role | States with data today | Declared, data built in layer 2 of #11048 |
|---|---|---|
| host | `host-first-day`, `host-filling`, `host-membership-consumption`, `host-trial-class`, `host-clients`, `host-learning-plans`, `host-collaborations`, `host-bookable-stand`, `host-studios-with-schedule`, `host-reference-syntez`, `host-content-hub`, `host-evening-with-a-full-room`, `host-debts-and-refunds`, `host-gates-and-acquirers`, `host-prod-like-non-teaching-owner` | — |
| teacher | `teacher-activation`, `teacher-pre-host`, `teacher-solo-regular-cycle`, `teacher-rents-a-room` | |
| student | `student-new`, `student-returning`, `student-membership-ending`, `student-debt`, `student-payments`, `student-google-sign-in-without-a-phone` | — |
| stand | `stand-verification`, `stand-mockups`, `stand-help-capture` | |

`demo-synthetic-phones` belongs to no state: it confirms the synthetic phone of every account the others made. `verification-stand-relations` (state `stand-verification`) runs in every profile that runs the stand, after `verification-stand-states` and `verification-stand-extras` whose classes it books on (FlowOS#10657); `StandCatalog.InNoProfile` lists a state's scenario that no profile runs, empty today, and the guard holds that list true.

### Reset a state to a new generation (layer 2 of #11048)

`pwsh scripts/tooling/stand-state.ps1 -BaseUrl <stand> -List` prints the catalogue the stand runs (name, role, `hasData`, `resettable`, `pendingLayer`); `-Reset <state>` resets one. It calls the signed door `GET /stand/states` and `POST /stand/states/{name}/reset`, which exist only where `VerificationStand:Enabled` is set (staging, local, demo) and are not registered anywhere else; with the switch on in Production the boot aborts. A reset **archives the current generation and seeds the next one under the same names**, so credentials, slugs and the help texts that name them stay valid:

- each space of the state gets a tombstone slug `old-<generation>-<slug>` and is deactivated (hidden from the catalogue, search and the public pages);
- each account of the state gives up its e-mail, phone key, password and sessions (the erased-account path of DEC-303), so it cannot sign in and its e-mailed links stop working; the row stays as a tombstone `old-<generation>-<id>` (the generation is in the name so the purge finds it, and an account a person deleted, `released-<id>`, is never taken for one);
- the state's scenarios then run again, unchanged, and find nothing under their constants.

What a reset refuses, by name: Production (`stand.forbidden_in_production`), an unknown state, a state with no data yet (`stand.state_has_no_data`), and a state that owns an account outside the stand domains (`stand.state_not_resettable`: the reference studio «Синтез»). Archived generations stay in the database until the purge (about a day); nothing is deleted by a reset. The proof of the rename on a real Postgres (unique e-mail, slug and phone key, ended sessions, dead e-mailed links) is `StandStateArchiveTests`.

### The purge and the end of a session state (layer 3 of #11048)

`StandGenerationPurgeService` runs only where the stand switch is on (never in Production) and purges at start and then hourly every archived generation older than one day (#12864: it used to wait for a Sunday window and a restart-prone host never reached it; nothing is remembered between runs, a run that finds nothing erases nothing). After a person's account goes, CRM clients of any studio that were linked to it are unlinked, the client record stays. A space is matched by its slug `old-<14 digits>-…` and an account by its user name of that shape, nothing else, so a live studio, a fresh generation and a person's own deleted account are never touched. What goes is what the archived space or account **owns** in every module database: `OwnedDataEraser` reads each module's EF model and deletes the rows of every type that implements `ITenantOwned` / `INullableTenantOwned` (by tenant) or `IPlatformOwned` (by person), children that hang from them by a foreign key that does not cascade first, plus the outbox rows of the tenant; then the tenant row and the account row. A type that only names a person in an audit column (DEC-142) is not touched. The census `OwnedDataEraserCoverageTests` fails when an owned table is left out of the plan, and `OwnedDataEraserRealSchemaTests` runs both plans against every module's migrated schema on a real Postgres. **Not covered:** the marker-less aggregates (the Conversations pair, the subscription shapes) carry no owner marker, so the purge leaves their rows; they hide behind the tombstone like the rest of an archived generation.

A **session state** is a state taken for one agent session with a TTL (the take lock is the ops side's, flowos-ops#2902). Its expiry calls `-Archive <state>` (`POST /stand/states/{name}/archive`, same switch, secret and refusals as a reset), which hides the generation and seeds nothing; the next purge erases it.

**What is planned on top of the catalogue** (the layers of #11048 and flowos-ops#2902): a lock so one agent holds a state at a time, the help-article capture reading its person from a state, and the demo stand on the same catalogue. Until they land a state is seeded once by its profile, as before. **Staging data is changed through the product or taken from a state — never by an SQL `INSERT`/`UPDATE`** (`AGENTS.md` → *Production*).

### The help capture reads its person and data from the catalogue (layer 5 of #11048)

`HelpArticleCaptureTests` no longer needs `FLOWOS_E2E_EMAIL` / `FLOWOS_E2E_PASSWORD`. For the host articles it takes `host-first-day`, for the student articles `student-payments` (the student who has paid, been refunded and owes — the person whose «Мої оплати» the article walks; with a student profile and a confirmed phone, which «Хто бачить ваш телефон і пошту» walks); `FLOWOS_HELP_HOST_STATE` / `FLOWOS_HELP_STUDENT_STATE` name another state. Each state is **taken**, **reset to a new generation** (`FLOWOS_HELP_RESET=0` skips it), its account is read from `flowos stand seed state`, and the session is minted through the stand's signed door (the call of `scripts/tooling/stand-session.ps1`, with the Cloudflare Access token on the stand's own host only) — no password anywhere. The states are released when the run ends.

What the host needs: the stand URL (`FLOWOS_STAND_STAGING_URL`, or `staging=<url>` in `~/.flowos/stand-urls`), `~/.flowos/stand-secret` and `~/.flowos/cf-access`, `flowos` on `PATH` with a session (a running `msg watch`), and a Chromium (`FLOWOS_E2E_CHROMIUM_PATH`). Run the built test with `--no-build`: a build through MSBuild's reused server loses the session `take` needs. A step whose state does not carry what its selector looks for is a finding, not a skipped picture — that is how a missing state shows (`student-debt` has no payment rows; `student-payments` was built for it).

### The demo stand holds the catalogue's states (layer 6 of #11048)

The demo stand is not a separate list of scenarios kept beside the catalogue: it boots `FLOWOS_SEED_PROFILE=demo`, staging boots `reference` (#3667), and a state is **carried** by a stand when **every** scenario of the state runs in that stand's profile (`StandCatalog.StandsCarrying`). The door's list (`GET /stand/states`, and `flowos stand seed list --stand <stand>` on the ops side) says it per state as `stands`: `["demo"]`, `["staging"]`, `["demo","staging"]` or empty. A state a profile runs only in part is not carried by that stand, because a reset of it there would create rows the stand's own boot never makes (`host-first-day` is `["demo"]`: both its scenarios run in `demo`, one in `reference`).

The daily reset of the demo stand — 04:00 Europe/Kyiv, the owner's ruling of 20.11 — is the ops scheduler's (flowos-ops#2902): it resets, one at a time and through the same signed door, every state whose `stands` holds `demo` and which is resettable. A state added to the catalogue joins that reset by having its scenarios in the `demo` profile — nothing else to register. `StandsCarryingTests` pins the readings and names the states with data that no stand boots in full (`stand-mockups`: the `mockups` profile only; `stand-verification` left the list when its last scenario joined the profiles, #10657): a new state that no stand boots fails there by name.

### The clips and the promo material read the same states (layer 6 of #11048, D11)

The take tool (`ClipTakeTests`, `scripts/tooling/clip-record.ps1`, #11802 — it replaced the `HelpClipRecordingTests` measurement) takes its person and data exactly as the capture does: the article's `state:`, reset to a new generation, its `overlays:` on top, a session minted through the signed door, the state released at the end (`HelpArticleStates.StateOf` is the one lookup both use). A take is JPEG frames plus `timeline.json` (viewport and scale, steps, events with the element's rect as shares of the viewport, the page-ready moment, the state and its generation, the stand and its build), written to a folder OUTSIDE the repository; a scenario is a help article's slug or a file outside the repository in the article's frontmatter format. `-Format reel` is a phone, 390x844 at scale 3; `guide` a desktop, 1280x720 at scale 1.5; the scale is set on the browser, and a take whose frame is not viewport times scale fails. Only the stand's own host is spoken to. The promo and scenario-video material of the product lives in the private marketing repo, not here (owner, 20.11; `CLAUDE.md` → *Subagents*, `flowos-marketing`): it keeps no data of its own and reads states by NAME from this catalogue — `flowos stand seed state <name>` prints a state's spaces and accounts, `scripts/tooling/stand-session.ps1` mints a session for one of them, and a state is reset before a take with `flowos stand seed reset <name>`. Nothing of that material is copied into FlowOS.

### Add a state

1. Add the scenario (below) or reuse one; add its name to a profile.
2. Add a `StandState` to `StandCatalog.All` with the scenarios, and the spaces and accounts by reference to the scenario's constants (`internal const`), never as copied strings.
3. `dotnet test tests/Unit/FlowOS.Tests.Unit.Web.Account --filter FullyQualifiedName~StandCatalogTests`.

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
5. Place it in a stand state (`StandCatalog`, above): `StandCatalogTests` fails for a scenario that belongs to none.
6. A value the scenario fixes or derives — a slug, an e-mail, a token, a hash under a unique index — must be free on the NEXT generation: a stand-state reset ARCHIVES the old generation, it does not delete it, so a second seed finds the old row still holding the value. Prove it with a test that resets through the real `StandStateReset` (`StudentPaymentsScenarioTests.AResetToASecondGeneration…`), not only a first seed: the `student-payments` link hash passed its first-seed test and failed the first reset on staging (#11169).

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

In an agent session this `ssh` needs an `ssh:staging` grant (the `grant-check` hook refuses without one):
`flowos grant request ssh:staging 60 --reason "<why>"`: the owner gets a card with Approve / Deny and his click grants it
(flowos-ops#3045); the signed phrase is only the fallback (`.claude/rules/hooks.md` → `grant-check`, flowos-ops
`docs/runbooks/grants.md`).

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

**A stand can carry a sandbox pair for ONE state (#11172).** Keys connected by hand do not survive a stand-state reset (it archives the tenant and the new generation starts with the placeholder), so the `student-payments` state reads an optional LiqPay **sandbox** pair from the stand's own settings, `VerificationStand__LiqPaySandboxPublicKey` and `VerificationStand__LiqPaySandboxPrivateKey`: when both are set its scenario connects them instead of the placeholder, so the studio's rail can charge, the guest's booking link offers the card row, and the help capture can walk the pay steps of «Як оплатити за посиланням»; when either is empty the placeholder stays, as above. The pair is a staging secret, never a live key and never in a tracked file: it lives in the staging secret store and reaches the container through the compose file's optional pass-through (flowos-ops). A sandbox pair moves no real money, and the capture stops before the provider's own page. `StudentPaymentsSandboxRailTests` (a real Postgres) pins both readings and reads only the two flags the app derives, never a key.
