# Power-Outage Source Blueprint

Trace IDs: DEC-399, D52-W1
Related: `air-alarm-source-blueprint.md` (the same shape, #7348), DEC-229, DEC-266, DEC-359, D48-A8 (amenity `power.generator`), `integration-guidelines.md`

---

## Purpose

A class that runs in a hall without light is a class that does not happen, or happens on a generator.
FlowOS already knows half of this — the space's amenity «Аварійне живлення» (D48-A8, key
`power.generator`, with hours of reserve). The other half — **when the grid is off at the space's
address** — comes from the distribution operators' outage schedules. This note fixes the shape of
that integration before any code: the port, the mapping of a space to its outage group, the events,
what the product shows, and the failure rules. It mirrors the air-alarm blueprint on purpose: both
are a public, region-shaped fact many spaces share.

> **Superseded in part by DEC-409 (owner 2026-11-14), pending ratification.** The first adapter is no longer Yasno: the source is the open data `outage-data-ua`, and the product shows an **information line only**: no slot status, no rule, no notification, no cancellation. Whether the host warning in «Актуальне» below survives that is **not decided** and goes to the owner. The queue is set by hand, not resolved from an address. The measurement and the per-region verdict are in `air-alarm-source-blueprint.md` → *Power schedules*. What still stands from this note: the provider-independent port and the quiet register (DEC-266).

## Owner rulings (2026-11-09, design chat)

| Ruling | Text |
|---|---|
| **What FlowOS does with it** | A **quiet line** on the class for everyone (no push to students — the same stance as the alarm, DEC-266), plus a **warning to the host** in «Актуальне» when a class falls into an outage **without backup power**, plus a filter «Зі світлом» in hall search. |
| **Source** | A **provider-independent port**; the **first adapter is Yasno** (Kyiv city, Dnipro). Other regions are a second adapter after their terms are agreed. The letter asking for terms is the owner's. |

## References read (2026-11-09) — not dependencies

Facts below are read from two MIT-licensed Home Assistant integrations the owner pointed to. They
show the **shape** of the sources; neither repository is a dependency, and the providers' own terms
of use are **not verified** — that is the owner's letter.

| Source | What it gives | Read in |
|---|---|---|
| **Yasno public API** `app.yasno.ua/api/blackout-service/public/shutdowns/…` | `addresses/v2/regions` → regions and DSOs; `addresses/v2/streets`, `…/houses`, `…/group` → an **address resolves to an outage group** («черга 3.1»); `regions/{region}/dsos/{dso}/planned-outages` → the **planned schedule** per group; `probable-outages` → the **probable** (statistical) schedule. No auth seen. | `denysdovhan/ha-yasno-outages`, `api/base.py` |
| **svitlo.live** proxy (`svitlo-proxy…workers.dev`) | One API over ~20 regions' schedules by queue/sub-queue, aggregated from DTEK/Yasno and regional operators; **a personal free server of one maintainer** (the README asks for donations to keep it up). | `chaichuk/svitlo_live` README, `api_hub.py` |
| **svitlobot** (`api.svitlobot.in.ua`) | **Actual** power presence from devices on the grid (a «channel» per place) — the real state, not the schedule. | referenced from `svitlo_live` blueprints |

So there are two different facts: the **schedule** (planned / probable — known ahead, what a host plans
around) and the **actual state** (light now / not now). This note builds the schedule; the actual
state is a later, optional adapter (see *Later*).

## Where the data lives (ownership)

Same split as the alarm:

- **The schedule of an outage group is not tenant-owned.** One group's schedule is one public fact
  shared by every space in that group → **`IPlatformGlobal`** (`PlatformGlobalScopeTests`), working
  name `OutageGroupSchedule` (`Provider`, `GroupKey`, `Kind` planned/probable, intervals, `FetchedAtUtc`,
  `ProviderUpdatedAtUtc`).
- **Per space** only the resolved group: a small tenant-owned record in Integrations, working name
  `SpacePowerSource` (`TenantId`, provider, `GroupKey` + display «черга 3.1», resolved-from address,
  status). No credentials.
- The **backup power** stays where it is — the space amenity `power.generator` with its hours
  (D48-A8). The integration reads it through the same BuildingBlocks read-port pattern as the alarm
  rule (Platform implements it); no copy.

```
Yasno (HTTP poll)
   │
Integrations.Infrastructure   ← the only layer that knows Yasno's payload
   │  OutageScheduleChanged (platform fact, per group)
   ▼
Integrations.Application      ← dedupe, diff, fan out to spaces by group
   │  SpaceOutageScheduleChanged (per tenant, via the outbox)
   ▼
Scheduling read model         ← «світло під час заняття» per class; host warning
```

Port: `IPowerOutageScheduleSource` — `ResolveGroupAsync(address|coordinates)`,
`GetScheduleAsync(groupKey, day)`; one adapter per provider; provider types stay in Infrastructure.

## Mapping a space to its group

1. At set-up (and when the address changes) the space's address resolves to the provider's group
   (Yasno: region → DSO → street → house → group). Stored with its display name.
2. The owner **sees and can correct** the group in settings — category «Розклад», row «Відключення
   світла · черга 3.1 ›» (a wrong silent mapping is worse than none, as for the alarm).
3. No address, or the address is outside every adapter's coverage → **no source**, status «не
   налаштовано» / «для вашої області ще немає джерела», nothing is shown on classes.
4. A **class with no space** (an in-person class at its own address, DEC-229 item 4) resolves the same
   way from the class's address; an online class has none.

## What the product shows

| Where | What | Rule |
|---|---|---|
| Class card / sheet, all roles | one quiet line under «Де»: «Відключення за графіком 18:00–20:00 · працює генератор» or «… · без резервного живлення» | only when an outage interval **overlaps the class**; planned wins over probable; probable reads «можливе відключення»; never a push |
| «Актуальне», host | «Потребує уваги · 2 заняття потрапляють у відключення без живлення ›» | only **planned** intervals, only classes in the next 7 days, only spaces **without** backup (or backup hours shorter than the overlap) |
| Hall search «Знайти зал» | filter «Зі світлом під час оренди» | a hall passes if no planned interval overlaps the slot, or it has backup power covering it |
| Settings → «Розклад» | «Відключення світла · черга 3.1 · Yasno ›» | resolved group, source status, last update |

Boards for these four places are drawn before code (board gate); this note fixes the behaviour, not the pixels.

## Event contract

**`OutageScheduleChanged`** — platform fact: `Provider`, `GroupKey`, `Kind` (Planned/Probable),
`Day`, `Intervals[]` (local start–end, Europe/Kyiv), `ProviderUpdatedAtUtc`, `SourceHash` (dedupe key =
hash of provider + group + kind + day + intervals).

**`SpaceOutageScheduleChanged`** — per tenant, one per space whose group matches: `TenantId`, `Kind`,
`Day`, `Intervals[]`, `SourceHash`. The contract type lives in BuildingBlocks (Scheduling must not
reference Integrations); the consumer is an `IOutboxEventHandler`.

## Failure and duplicate rules

| Case | Behaviour |
|---|---|
| Same schedule fetched again | Dedupe on `SourceHash`; no event. |
| Schedule changes during the day (operators republish often) | A new hash → a new event; the per-class line and the host warning are recomputed. |
| Provider unreachable / payload changed shape | Status «недоступне» in settings; the **last known schedule is shown with its age** («станом на 14:05»); no guessing; an alert to `#ops-attention` after 3 failed polls. |
| Poll cadence | One poll per **group** (not per tenant) every 15 min, 06:00–24:00; the provider sees FlowOS once, whatever the tenant count. |
| Schedule absent for a day | Nothing shown — absence of a schedule is not «light is on» and is never rendered as such. |

## Air alarms — one more provider option

The owner pointed to the **Kyiv city data portal**, which publishes air-alarm notifications by
**webhook** (kyivcity.gov.ua news item, 2026). This is a **push** source, official, Kyiv-only — a
third option for `IAlarmSignalSource` next to the two alert-map APIs in `air-alarm-source-blueprint.md`.
The page could not be fetched from the agent environment on 2026-11-09, so its payload, subscription
and terms are **unverified**; the build Task confirms them first.

## Later (not in this note's scope)

- **Actual state** (svitlobot-style device feed): «світло є зараз» on the space; optional per space.
- **Other regions:** a second schedule adapter (svitlo.live or the regional operators directly) once
  terms are agreed — a one-adapter change behind the same port.

## Open questions

1. Terms of use of Yasno's public API for a commercial product (owner's letter).
2. Whether the host warning should also count **probable** outages (today: planned only).
