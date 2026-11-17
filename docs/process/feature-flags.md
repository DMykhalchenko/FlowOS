# Feature-Flag Policy

Trace ID: TRC-PROC-FEATURE-FLAGS-001

## Purpose

State **when** behaviour must sit behind a flag, and the lifecycle a flag follows — so the weekly
release window (`project-management/release-windows.md`) can promote `main` on schedule without ever
choosing between shipping broken behaviour and slipping.

This is the **policy**. The **mechanism** — scopes, the provider rules, `IsProAsync` plan gating — is
`docs/architecture/feature-flags.md` (TRC-FEATURE-FLAGS-001). Policy says *what and when*; architecture
says *how*. The two must not be conflated, and this document does not restate the mechanism.

## The one flag kind this policy governs: the release flag

FlowOS already has runtime gates — but **none of them is a release flag**, and reaching for one of them
to hide unfinished work is a category error:

| Existing gate | Answers | Not a release flag because |
|---|---|---|
| `ExternalCapability` (`IProviderCapabilityRegistry`) | is this provider licensed/configured/active for this **tenant** | it is tenant-scoped provider *licensing*, not a dev toggle |
| `IIntegrationFeatureFlags` / `IPaymentFeatureFlags` | which providers the platform *offers* | a static platform list, flipped by config, not per-change |
| `IProEntitlementQuery.IsProAsync` | is this subscription **paid** | it gates a *finished* capability by plan, not an *unfinished* one by readiness |

A **release flag** answers a fourth question none of those does: *is this user-visible behaviour finished
and verified enough to be seen?* It exists so that incomplete work can be **merged and promoted while
staying dark**, and it is removed once the work is done. This is the kind this policy is about.

The mechanism is built (#6980): declare a flag in `ReleaseFlags` and read it through `IReleaseFlagGate`
(`FlowOS.BuildingBlocks.Application.Releases`), the single injected read path usable from Web and
Application. How to declare one and its config convention are in `docs/architecture/feature-flags.md`.

## What must be flagged

**Any user-visible behaviour that is merged to `main` before it is complete and staging-verified.**

If a change is whole and verified, it does not need a flag — it simply ships. A flag is for the case
where code must land on `main` (to keep merging continuous and avoid long-lived branches) *before* its
behaviour is ready for a user to meet. The test is **user-visible**: an internal refactor, a new
unused service, a migration that adds a nullable column — none is user-visible and none needs a release
flag. A new page, a new button, a changed flow, a new field a user can see or act on — does, until it is
done.

**Default-off, always.** A release flag is born off and stays off until the behaviour behind it is
complete and verified on staging. A flag that defaults on is not a release flag — it is a merged feature
with an off switch nobody will find.

## Per environment: on at staging, off in production

"Default-off" is the code default and the **production** state. **Staging is the opposite: a flag is `true`
in `src/Web/FlowOS.Web/appsettings.Staging.json` from the PR that declares it** — owner rule, 2026-10-18.
Behaviour that is dark on the stand where it is verified cannot be verified, and "staging-verified" in
*Enable* below means exactly this: it was on, and someone used it. Production stays off until the owner says
so; `appsettings.Production.json` names no flag, or `false`.

Two guards keep this from decaying (`ReleaseFlagEnvironmentTests`): every flag in `ReleaseFlags.All` must be
`true` in `appsettings.Staging.json` unless it is on that test's named exception list, each entry carrying
its reason; and production may run only the flags on its allowlist, which is the owner's word written down.
A flag held off at staging is a decision, so it needs a reason in the list and leaves the list in the change
that turns it on.

**An environment variable beats these files.** The stand compose forwards each flag as
`Release__<Group>__<Name>: ${…:-<default>}`, so a `:-false` default on staging silently switches off a flag
FlowOS turned on (measured on the running staging container, flowos-ops#2461). Staging composes default to
`true`; prod and demo to `false`.

**Enabling a flag in production is a separate PR, on the owner's word** (owner, 2026-10-18 14:20). Nothing
else turns one on there, including the PR that declares it.

**Declaring a flag touches several places, and `ReleaseFlagDeclarationPlacesTests` (flowos-ops#2781) names every
missing one in a single message:** `ReleaseFlags.cs` (declaration and `All`), `appsettings.Staging.json`, the row in
the table below, the unit mirror `ops-release-flags.txt`, and — where flowos-ops is checked out — its
`deploy/flowos/release-flags.txt` and the `Release__…` passthrough in the staging, prod and demo composes.

### The flags — the owner's ruling per environment (DEC-368; the seventh, `Release.Feed.ClassRow`, follows the staging-on rule of 2026-10-18)

This table records the owner's intent and the condition each flag has before production. What is *actually*
on is `appsettings.*.json` and `ReleaseFlags.All`; the table does not replace them and goes stale when a flag
is added or removed, so read the files when the two differ.

| Flag | Staging | Production |
|---|---|---|
| `Release.Delivery.ReleaseNotifications` | on | **on** — the one flag `appsettings.Production.json` names as `true` |
| `Release.Booking.EmbedWidget` | on — `true` in `appsettings.Staging.json` and, at the owner's ruling, also on through the compose environment; keep it; the task to switch it off is cancelled | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off |
| `Release.Scheduling.EventWizard` | on | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off |
| `Release.Scheduling.EventWizardSelf` | on | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — built in slices (#7431), on the owner's word when «Веде», «Де», the terms and their lock are done |
| `Release.Scheduling.ClassPlaceItem` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the item «Додайте адресу заняття» (#8950, INV-SCH-020) has its row in layer 4, by the board; the owner says when |
| `Release.Attendance.WhoCameSheet` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the sheet «Хто прийшов» (#7351, DEC-211) replaces the roster's Present/Absent buttons; the owner says when |
| `Release.Attendance.SealedRosterCorrection` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — fixing the list of a class that is over, inside 48 hours of its end (#9161, DEC-390, boards `AttendSealed`); the owner says when |
| `Release.Feed.SoonBanner` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the «Скоро» strip at the top of «Актуальне» (#8762, DEC-273, board `ActualSoon`); the owner says when |
| `Release.Account.TelegramSignIn` | off (#9154, owner 2026-10-30) — `false` in `appsettings.Staging.json`; was on by the owner rule 2026-10-18 | off — the Telegram row of the sign-in door and sheet, the start of the Telegram sign-in and the platform-webhook monitor (#9152); the owner does not need the bot (2026-10-30) and says when it comes back, removal-by 2027-03-31 |
| `Release.Account.ReviewAccount` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows (flowos-ops#2735) | off — the phone-gate exemption of a review account (#10222, DEC-401) is for the days a Meta App Review runs; the owner turns it on for those days and off after, removal-by 2027-03-31 |
| `Release.Practitioner.DisciplinesBoard` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the teacher's «Що викладаю» by the TeachDisc boards (#9311, D49): «Мої», directions as folds, ★ and year, «Для кого», «Своя»; the owner says when; the four sensitive audiences stay locked until the privacy review (DEC-354); removal-by 2027-02-28 |
| `Release.Landing.Directions` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the landing's «Напрями» section and its bar item (#7688 layer 4/4, D51): nine directions with «Знайти →» to `/practitioners?dir=`, «Для кого», the card for a skill that is in no list; the owner says when; removal-by 2027-02-28 |
| `Release.Classes.Catalogue` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | on from the owner's word of 2026-11-10 (#9976): the boards of baseline §4.8 and the link boards are ratified, the pages and the guards of §4.7 are merged; the flowos-ops stand composes default it to `true` for demo and prod (flowos-ops#2715) and prod changes at its next recreate. Still the owner's to read: the real supply (`GET /api/platform/class-catalogue/supply`), the thresholds and the `classesOfUk` phrases. Off again by `Release__Classes__Catalogue=false` and a recreate |
| `Release.Attendance.StudioLessOccurrence` | on, once the fail-closed mail holds (below) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off; **a run with the owner's mailbox is a condition for production** |
| `Release.Spaces.PremisesWizard` | on | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off |
| `Release.Leasing.FindHall` | on | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off; to production **after #8008 and on the owner's word** |
| `Release.Notifications.ClassTermsChanged` | on — its mail goes to the sink or test mailboxes only (#8029) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off; **the owner reads the rendered letter on staging first, then says so** (#8129). It is a flag of its own because the edit that triggers it also comes from the flat form, which the wizard's flag does not cover |
| `Release.Feed.ClassRow` | on (owner rule 2026-10-18, everything behind a flag is on at staging) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the row is built in slices (#7315), on the owner's word when they are done |
| `Release.Shell.DesktopRail` | on (owner rule 2026-10-18, everything behind a flag is on at staging) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the rail changes the frame of every desktop page (D46-N5); the owner says when, removal-by 2027-01-31 |
| `Release.Shell.MenuBoard` | on (owner rule 2026-10-18, everything behind a flag is on at staging) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the «Меню» replaces the main navigation; the owner says when, and not before the rows' captions have their readers (his answer 2026-10-22); removal-by 2027-01-31 |
| `Release.Platform.OperatorPro` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json` | off — the operator's «Видати Pro» / «Призупинити Pro» keys and forms (DEC-415, #10646), Admin only; the owner says when, after a real grant to `demo-collab` is read through the widget; removal-by 2027-02-28 |
| `Release.Menu.OwnPages` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json` | off — «Плани навчання» (space, teacher) and «Мої викладачі» as pages of their own in place of settings categories (D52-N17, #10622); the owner says when, removal-by 2027-02-28 |
| `Release.Calendar.PhoneBoards` | on — the owner's word of 2026-10-21 18:47 («включаем») replaced his earlier «off until its zones match the boards»: it cannot be tested while dark, and the staging compose default follows it (flowos-ops) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the phone «Календар» by the boards (#8201, C6), built in slices; on at the owner's word |
| `Release.Calendar.FollowerDetail` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the compose passthrough for the three stands and the flowos-ops `release-flags.txt` line are flowos-ops#2535 | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the class detail of a person who only follows it, by the board `EventFollower`, read through `EventAccess` (#8350, DEC-377); the first screen on the stored person · occurrence relation, the owner's and the student's combinations follow; on at the owner's word, removal-by 2027-01-31 |
| `Release.Calendar.StudentDetail` | on at staging (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the compose passthrough and the flowos-ops `release-flags.txt` line go with the flowos-ops mirror change | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the class detail of a student who has not booked it, by the board `Detail` (#8254): hero with the space chip, serif title with the day · time · hall line, the strip of three, the teacher and space rows, the place's conditions, the cancellation line; on at the owner's word, removal-by 2027-01-31 |
| `Release.Calendar.MyRequests` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the compose passthrough and the flowos-ops `release-flags.txt` line follow the flowos-ops list | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the author's requests and drafts in the phone «Календар» by the board `MyRequestsCalendar` (#8266, DEC-373); needs `Release.Calendar.PhoneBoards`; on at the owner's word, after the tap opens the wizard on «Перевірка»; removal-by 2027-01-31 |
| `Release.Conversion.OwnerRequest` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the compose passthrough and the flowos-ops `release-flags.txt` line follow the flowos-ops list | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the form of `/bring-flowos` by the boards `BringFlowOS` / `BringFlowOSError` / `BringFlowOSDone` (#7575 layer 2/3, DEC-312): role, space, city, one contact, the consent line; the endpoint already takes both shapes (layer 1/3). On at the owner's word, after `/platform/conversion-leads` shows the new fields (layer 3/3); removal-by 2027-01-31 |

**A flag that sends mail is turned on at staging only after the mail cannot reach a real person.**
`StudioLessOccurrence` starts sending reminders and closing letters (owner, 2026-10-18 14:20): staging must
send only to the sink or to test mailboxes. The recipient policy is fail-closed (#8029), and the check after
switching it on is a letter to an address outside the list: it did not leave, and it is in the log and in the
sink (owner, 2026-10-18 21:40).

## Lifecycle

A release flag has exactly three stages, and the third is not optional.

1. **Introduce** — add the flag **default-off**. Record, where the flag is declared: its **owner** (who
   decides when it flips) and a **removal deadline** (a date, not "later"). A flag with no removal date is
   debt with no creditor.
2. **Enable** — flip it on **only when** the behaviour is complete *and* staging-verified with the actual
   action taken (not a screenshot — Definition of Done). The owner flips it. Enabling is a deliberate act,
   not a side effect of merging.
3. **Remove** — once enabled and stable, **delete the flag and the now-dead off-branch** by the recorded
   deadline. The behaviour becomes unconditional. A flag left in after its deadline is a dead mechanism
   that decides nothing (`docs/architecture/feature-flags.md` records the `IsAtLeastAsync` case — a gate
   with no caller is worse than no gate, because it reads as protection).

## Naming

A release flag names the **behaviour** and reads true-when-visible:

```
Release.<Area>.<Behaviour>        e.g. Release.Scheduling.RecurringSlots
```

`Release.` marks it as a temporary release gate — distinct from `ExternalCapability.<Provider>` (the
architecture doc's provider convention) — so a reader and a cleanup sweep can tell a flag that is *meant
to be removed* from one that is permanent. The `ReleaseFlag` constructor enforces this `Release.<Area>.<Behaviour>`
shape; the configuration key is the same name with `:` separators (`docs/architecture/feature-flags.md`).

## Both states are tested

A flagged path has tests for **both** the on and the off state. Off is not "untested by default": the
whole point is that users meet the off state in production until the flip, so the off state is the one
that must be provably safe. Enabling later must not be the first time the on path runs. Neither state may
rot behind the flag.

## A hotfix never depends on a flag state

A hotfix (`release-windows.md` → *Hotfix lane*) must work **regardless of any release flag being on or
off**. An emergency fix is never gated behind a flag that must first be flipped, and never assumes a flag
has already flipped. If a fix's correctness depends on a flag's position, it is not a hotfix — it is a
feature enable, and it rides a window. This keeps the emergency path free of the one kind of state most
likely to be wrong at 3 a.m.

## References

- `docs/architecture/feature-flags.md` — the mechanism (scopes, `ExternalCapability`, `IsProAsync`), TRC-FEATURE-FLAGS-001
- `project-management/release-windows.md` — why unfinished work must be flag-gated so the window never slips
- `definition-of-done.md` — the flag DoD item and the live-verification requirement enabling relies on
- `#6980` — the release-flag mechanism this policy depends on (`IReleaseFlagGate`, `ReleaseFlags`)
