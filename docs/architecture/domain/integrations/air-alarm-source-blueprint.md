# External Air-Alarm Source Blueprint

Trace IDs: D16-A2, DEC-229, D23-I3, DEC-260, DEC-409
Issue: #7348 (parent #7286)
Related: DEC-266, DEC-359, owner answers 2026-11-14 (provider, yellow level, power schedules), DEC-227, DEC-273, `integration-guidelines.md`, `integration-ownership-blueprint.md`

---

## Purpose

DEC-229 item 7: the external alarm source is its own Task, and **nothing is implemented by it**. This note records the question and the contract so that the consumer Task (#7347, the `Alarm = 4` slot status) and a later build Task have one agreed shape to work against: which provider options exist, how a space is mapped to a region, what happens on a failed or duplicate signal, the event contract, and how the signal feeds the space's alarm rule.

No code is merged by this issue. Everything under *Open questions* is a decision the owner has not made; this note does not make it.

## What is already ratified (inputs, not proposals)

| Fact | Source |
|---|---|
| FlowOS does not announce an alarm. It shows the state of the class and the studio's rule in a quiet banner; no push, no sound. | DEC-266 (D22-A1, D24-A1) |
| The signal source is chosen in the settings of a space as «Джерело сигналу». | DEC-260 (D23-I3), D16-A2 |
| The rule for an alarm is `ShelterAlarmOutcome` (`PauseAndShelter` · `ContinueOnSite` · `Cancel`) plus, for `PauseAndShelter`, a threshold (default 45 min, 1–240) and a note. It lives in the tenant's `PlaceCharacteristics`; the premises wizard writes it. | DEC-359 |
| The rule stays in Platform. Scheduling reads it through an explicit read port in BuildingBlocks implemented by Platform; no second copy, no module reference. | Owner answer on #7347, 2026-10-28 |
| A space has one address; its halls share it. So a space maps to exactly one region. | DEC-229 item 9 |
| `Alarm = 4` is appended after `Paused = 3`; a class in alarm never goes to `Abandoned` through `OccurrenceTimeoutPolicy`. | DEC-229 items 5–6 |
| «Продовжуємо на місці» still puts the class into `Alarm` (banner, no threshold); `Cancel` has no threshold. | Owner answer on #7347 |
| Past the threshold the class becomes «перенесено, час уточнюється»; bookings and payments are kept; the host picks the new time; students may cancel without loss. | Owner answer on #7347 |

## Where the signal lives (ownership)

The alarm state of a region is **not tenant-owned data**: it is one public fact that many spaces share, and FlowOS holds one credential for it, not one per space. So it follows the platform-global scope (`IPlatformGlobal`, guarded by `PlatformGlobalScopeTests`), not `ITenantOwned`.

What *is* per space is only the choice of source and the resolved region. That is a small tenant-owned record in the Integrations module (working name `SpaceAlarmSource`: `TenantId`, source kind, resolved region, status), edited by «Джерело сигналу». It carries **no credentials** and so does not need `ExternalAccount`.

`ExternalProvider` (`Google`, `Meta`) is an OAuth-per-account concept and should not be stretched to cover this; the alarm provider is a platform adapter behind a port, in the style of the other adapters in `integration-guidelines.md` (provider types stay in Infrastructure).

```
alarm provider (HTTP poll or push)
   │
Integrations.Infrastructure   ← the only layer that knows the provider's payload
   │  RegionAlarmChanged (platform fact)
   ▼
Integrations.Application      ← dedupe, order, reconcile, fan out to spaces by region
   │  SpaceAlarmChanged (per tenant, via the outbox)
   ▼
Scheduling handler            ← reads the space's rule through the BuildingBlocks port (Platform implements it)
```

## Provider options

Facts about third-party services below are **from general knowledge, not verified in this repository or against live documentation**. Each needs a confirmation pass (terms, rate limits, region identifiers, commercial-use licence) before the build Task starts.

| Option | Shape | For | Against / to confirm |
|---|---|---|---|
| A public alerts API from an Ukrainian alert-map service (two are commonly used: `alerts.in.ua`, Ukraine Alarm) | HTTP API, API token, regions by oblast / raion / hromada, polling and/or a push channel | Structured, region identifiers, fits a port | Token and terms of commercial use; polling cost against the rate limit; how fast a clear arrives; each service has its own region id scheme |
| An official alert channel read by a bot | Parse a messenger channel | No contract with a vendor | Free text, no region ids, parsing breaks silently, reliability is not guaranteed. **Not recommended** |
| Kyiv city data portal webhook (owner pointed to it 2026-11-09, DEC-399) | Push (webhook), official city source, **Kyiv only** | Official, push — no polling, fast clear | Payload, subscription and terms **not verified** (page unreachable from the agent environment 2026-11-09); Kyiv only, so other regions still need an API option |
| Manual signal | An operator or the space's owner presses «Тривога» / «Відбій» | No external dependency; the degraded path when the provider is down | Not a source on its own; a late human is worse than a feed |

**Owner ruling, 2026-10-28:** the provider is the owner's to choose: the terms are asked of **both** services and the choice follows their answer (the letter is the owner's). **Until then the terms are unverified** — nothing in this note about either service is a fact to build on — and the build is a provider-independent port (`IAlarmSignalSource`) plus the manual signal, which needs no provider. A second provider stays a one-adapter change.

## Region mapping from the space's address

The space already carries what is needed: `Tenant.Coordinates` (a `GeoCoordinates?`), `StreetAddress`, `AddressLocality` (DEC-229 item 9 keeps one address per space).

1. At set-up, resolve the coordinates (fallback: the locality) to the provider's region identifier and **store the result with the region's display name** on the space's `SpaceAlarmSource`. The mapping is computed once, not on every signal.
2. The owner sees the resolved region in «Джерело сигналу» and can correct it. A wrong silent mapping is worse than none, so what the space listens to is always visible.
3. The mapping is recomputed when the space's address changes, and the owner is told it changed.
4. A space with no address or coordinates has **no source**: status «не налаштовано», nothing is paused, and the settings row says why.
5. **Granularity (owner 2026-10-28, by canon): a space is in alarm while the alarm is active in ANY unit that contains it** — oblast, raion or hromada. The narrowest unit never cancels a wider one: safety outweighs a false pause. So the space's state is derived from all containing units, and it clears only when none of them is active. The mapping therefore stores the whole chain of containing units the provider knows, not one id.

## A class with no space: where its region comes from

Owner, team chat 2026-10-28 11:08 (a consequence of his ruling of the same day that an in-person class with no studio gets an alarm):

- **The source is the class's own address** — `ClassPlace` of #7346 (DEC-229 item 4): its coordinates resolve to the units that contain them (oblast · raion · hromada), and the alarm applies when it is active in **any** of them, exactly as for a space.
- **A city with no coordinates:** the units of the city are taken.
- **No address at all** (an in-person class with no place): there is no alarm.
- **An online class:** no alarm.
- **The practitioner's profile city is not a fallback.** It is the person's place, not the class's, and may differ from it.

**A gap found while checking this, and not yet closed:** the owner's rule «an in-person class with no studio must carry an address» is **not** enforced today. Checked in code on 2026-10-28: the one place rule in `ScheduleSlot` is `schedule.hybrid_class_requires_place` (Hybrid only); an in-person class with no hall, no address and no studio is created without error and is read as «Online» by the places that need a location string (`ResolveLocation`, the created event, the iCal feed's no-location convention). #7346 added the studio-owned address, not this rule. Until it exists, a class with no address silently gets no alarm, which is the safe direction but not a visible one. The rule is a validation on the creation and edit paths of a studio-less in-person class and belongs with the consumer of this note, not here.

## Event contract

Two events, both written out in full here so the consumer Task does not invent them.

**`RegionAlarmChanged`** — platform fact, produced by the adapter, not tenant-scoped.

| Field | Meaning |
|---|---|
| `SourceEventId` | the provider's identifier for the change, or a deterministic hash of (provider, region, state, provider timestamp) when it gives none; the dedupe key |
| `Provider` | which adapter produced it |
| `RegionId` | the provider's region identifier |
| `State` | `Active` or `Cleared` |
| `ObservedAtUtc` | when the provider says it changed |
| `ReceivedAtUtc` | when FlowOS saw it |

**`SpaceAlarmChanged`** — the per-tenant fan-out, one per space whose resolved region matches. It is the event Scheduling consumes.

| Field | Meaning |
|---|---|
| `TenantId` | the space |
| `State` | `Active` / `Cleared` |
| `StartedAtUtc` | when the source says this alarm began (its `ObservedAtUtc` of the first `Active`); used to order and dedupe signals and for tracing. **It is not the banner's episode key** — see below |
| `SourceEventId` | carried through for tracing |

**The episode (DEC-273) is «slot + the moment it began»**, not the space plus a moment: the banner is hidden per class, and a class's moment is the `EnteredAtUtc` of its own `ClassAlarmEntered` (Task #7347, layer 1), which is when *that class* was held, not when the space's alarm began. Two classes of one space can have different moments inside one source alarm. So the banner reads the class event; `SpaceAlarmChanged.StartedAtUtc` stays a source-side fact and the consumer must not use it as the banner mark.

Both are `sealed record` domain events (code conventions). Because Scheduling must not reference Integrations, the `SpaceAlarmChanged` contract type has to live in a shared project (BuildingBlocks), and the Scheduling handler is an `IOutboxEventHandler` registered for it. Where exactly that type sits is for the consumer Task to settle against the architecture tests; this note fixes the fields, not the namespace.

## How it feeds the space's rule

**Built as layer 4 of 5 of #10378 (owner 2026-11-14: a reconciliation, not an event handler).** There is no `SpaceAlarmChanged` event and no `IOutboxEventHandler` for it: `AlarmConsumerSweeper` (Web, a composition because it spans Integrations, Platform and Scheduling) runs once a minute behind `Release.Integrations.AirAlarmSource` and reconciles the CLASSES with what the database holds — so it survives a restart and catches a class that enters the window mid-alarm. A space is IN an alarm when its region reads red on the map (`AlarmRegions`: oblast level; Kyiv city 31 is not Kyiv oblast 14) unless it chose «Лише вручну», or when a hand-announced alarm of the space is red (`RegionAlarmState` of provider `manual`, region id = the space's tenant id; written by layer 5). A class of such a space that is **running now or starts within 60 minutes** (interval overlap, open or paused, not online; `IAlarmWindowSlotReader`) goes into `Alarm` with its own `EnteredAtUtc` (DEC-273) through the existing `EnterSlotAlarmHandler`, which applies the shelter rule of the space (item 1 and 4 below stay its business); a class in `Alarm` whose space is no longer in one comes out (`EndSlotAlarmHandler`). **Yellow never holds a class. A manual alarm is ended only by a manual all-clear: the map's all-clear leaves it.** A provider that is down leaves the database as it was, so an outage never starts or ends an alarm. Not covered yet: a class with no studio (its place is the class's own), the threshold's «відбій не надійшов» action item after 3 hours (it ends by the manual all-clear, layer 5), and the yellow line on the pages (the next piece of the same layer). Item 2 below describes the contract the sweep implements; the steps read as when it was written, for an event.

The consumer (Task #7347) does, on an alarm of the space:

1. Read the space's rule through the BuildingBlocks port that Platform implements (`ShelterAlarmOutcome`, threshold, note).
2. For each class of that space that is running or about to start in the alarm window, `EnterAlarm` — for **all three** outcomes, since «Продовжуємо на місці» also shows the banner. **Owner 2026-10-28 (#7347):** the alarm **overrides a pause** — `EnterAlarm` is allowed from `Paused`, and after the all-clear the class returns to `Paused`. The consumer still must skip, not fail, on a class the aggregate refuses: a draft, a cancelled or an already-ended class (`schedule.slot_not_open_for_alarm`, `schedule.slot_already_ended`). An exception inside an outbox handler becomes a retry or a dead letter, so one such class would stall the whole space. A class already in `Alarm` is a no-op by design (a repeated signal is not an error). **A class with no space** (an in-person class at an address, no studio) also gets alarms, by the default rule «Пауза й укриття» with the 45-minute threshold and a banner with no route (the shelter is unknown); the practitioner may end it by hand; an online class gets none. How such a class finds its region is the next section.
3. `PauseAndShelter`: if the alarm outlasts the threshold, the class becomes «перенесено, час уточнюється» and an action item reaches the host («Потребує дії · оберіть новий час», with the hint «той самий час через тиждень, якщо зал вільний»). Bookings and payments stay.
4. `Cancel`: the class is cancelled as a transition out of `Alarm`.
5. On `Cleared`: `EndAlarm` for classes still in the episode.

**Notifications (owner 2026-10-28): DEC-266 stands.** An alarm is a quiet banner, never a notification. The sentences of DEC-229 item 7 and DEC-227 A2 that say the booked «get a notification with the route» are marked *Superseded by DEC-266* in the decision log. What stays is the notification of the **new time** after a move past the threshold — a different event. The route to the shelter is the banner line («укриття 3 хв»), not a message.

## Sources chosen (2026-11-14)

Checked against the providers' own pages on 2026-11-14; each item is still **measured on a real token before the adapter relies on it**.

- **`alerts.in.ua` — primary.** Free (the project lives on donations), a token by request form, **polling only**. Limits stated by the service: 8–10 requests a minute soft, 12 hard — so **one** platform poll for all regions, never per space. `/v2/iot/active_air_raid_alerts.json` returns one string covering every region uid (per uid: active / partly / none), which fits a single reconcile read. The service says it is not meant for critical infrastructure — consistent with DEC-266: FlowOS shows a state, it does not warn people.
- **Ukraine Alarm via `siren.pp.ua` — fallback adapter.** A public wrapper used by Home Assistant (10 s polling, no key mentioned there); kinds: air (red / yellow), artillery, chemical and others. Built as a second `IAlarmSignalSource` adapter, switched on by the operator only when the primary is down; its terms of use are confirmed first. Two adapters never vote (*Two sources disagree* above): one is active at a time.
- **Yellow level** — shown, never acted on (answer 6).

### What the providers' own pages say (read 2026-11-14, #10378 layer 0)

Read from `devs.alerts.in.ua` and `siren.pp.ua` / its GitHub repository on 2026-11-14, by one reader, once. **Nothing below is measured on a real token or a live response** — the token has not arrived — so each item still has to be confirmed by the first recorded response before the adapter relies on it.

**`alerts.in.ua`**

- **Base address** `https://api.alerts.in.ua`. The token goes in `Authorization: Bearer <token>` (a `?token=` query parameter also exists and is **not used** here: a token in a URL lands in logs). `If-Modified-Since` with the previous `Last-Modified` is documented «for all APIs»; `304` means unchanged. No `ETag`.
- **`/v2/iot/active_air_raid_alerts.json`** is one string whose character position is the region **UID, read 0-based** (the docs index the body as `body[uid]`). Characters: `N` none · `R` active, red · `Y` active, yellow («попередня загроза») · **`P` partial** (some districts or hromadas of this unit are in alarm, the unit itself is not) · a **space** where no UID is assigned. The docs call it «JSON containing a string» but their curl example shows the bare string with no quotes: **the parser accepts both and the first recorded response decides which.** The older v1 form uses `A` for any active level and loses the yellow/red distinction — not used.
- **`P` is not an alarm for a space.** A `P` on an oblast says only that something inside it is active; the space is in alarm when `R` stands on a unit that **contains it** (hromada, raion, oblast — answer 2 above). The narrowest unit's `N` never cancels a wider unit's `R`, and a wider unit's `P` never starts an alarm for a narrower one.
- **`/v2/iot/active_air_raid_alerts_by_oblast.json`** (27 characters) is in a **different order from the UID table** (Crimea first, Kyiv city at index 9, while the UID table lists Kyiv city as 31). It is not used; reading it by UID would put a region's state on another region.
- **`/v1/alerts/active.json`** carries the details: `location_uid`, `location_type`, `alert_type` (`air_raid`, `artillery_shelling`, …), `alert_level` (`red` / `yellow`), `started_at`, `finished_at`, `threats`. Used only if layer 1 needs `StartedAtUtc` from the source; the single-string endpoint is the reconcile read.
- **Limits:** 8–10 requests a minute from one IP soft, 12 hard; over it `429`, and «systematic» violation blocks the IP and the token. Errors: `401` token missing, wrong, revoked or expired; `403` IP blocked or not available in the country; `429`. One platform poll every 10–15 s is 4–6 a minute.
- **A public service must proxy**, never hand the token to a page or an app: FlowOS polls from the server and its users never reach the provider.
- **Terms:** use is «at your own discretion and risk», «do not use the API for critical infrastructure», updates may lag, no continuity is promised, the project is run by volunteers and funded by donations. Using the API means accepting «встановлені Правила»; **no link to them was found in the page text that was read**, so commercial use, attribution and a licence are **unknown**, not «none». The owner's request through the same form is where that gets answered; the page itself says nothing on commercial use, and FlowOS's own stance (DEC-266: a state, never a warning) matches its «not for critical infrastructure» disclaimer.

**Ukraine Alarm through `siren.pp.ua` (the fallback)**

- **A one-person wrapper** (the page signs «Pavlo Annekov © 2022»; repository `PaulAnnekov/uasiren`) of the upstream `api.ukrainealarm.com`. The page is a single line with **no terms, no licence, no privacy text**, and **the repository states no licence**.
- **Endpoints seen in its client:** `https://siren.pp.ua/api/v3/` + `alerts`, `alerts/{region_id}`, `alerts/status`, `regions`; GET; no key and no token; limit stated in its README **50 requests a minute per IP**. **The response fields were not read** — the client returns parsed JSON without naming them and the upstream Swagger answered `403` — so the adapter cannot be written from this note; it needs a recorded response.
- **Precondition to switch it on, therefore not met:** its terms of use **cannot be confirmed from its own pages because there are none**. The operator's decision to enable it needs either the author's written word (a person, an open issue on the repository) or the upstream service's terms (`api.ukrainealarm.com`, not readable here). Until then the fallback adapter may be built against recorded fixtures but stays off.
- **Not used:** a messenger channel parser (above); `alerts.energy` for power (paid).

## Power schedules (information only)

A space may see the planned outage window for its address next to the class: «За графіком світла не буде 14:00–18:00». It is **information, nothing else**: no slot status, no rule, no notification, no cancellation (the same quiet register as DEC-266).

- **Source:** the open data set `outage-data-ua` (GitHub, MIT) — one JSON file per region (`regionId`, `lastUpdated`, `fact`, `preset` with hourly schedules per queue, `lastUpdateStatus`), plus regional repositories in the same format. Volunteer-run, no SLA.
- **Read** by one platform poll every 10–15 minutes of the raw files; platform-global data (`IPlatformGlobal`), like the alarm state.
- **Queue:** the space's queue is set by hand in its premises settings (the data sets publish schedules by queue, not by address). No queue — no line.
- **Stale or missing data shows nothing.** If `lastUpdated` is older than the schedule it describes, or the region is not covered, the line is absent rather than wrong.
- **Before any code (first slice, no code):** measure which regions are covered (Kyiv city and oblast first), how fresh `lastUpdated` stays over three days, and whether the schema changed between commits. Record it here; a region without data is not built for. **Measured 2026-11-14, see below.**
- Behind its own default-off flag (working name `Release.Integrations.PowerSchedule`).

### The source since 2026-12-07: `uapowerguardkit/outage-data-ua` (#12325)

The repository measured below, `Baskerville42/outage-data-ua`, answered 404 on 2026-12-07 and prod could not fetch any region. The owner chose `https://github.com/uapowerguardkit/outage-data-ua` the same day, with the source named on screen («Дані: outage-data-ua», a link) and in `NOTICE`.

Measured on 2026-12-07 ~16:10 (Kyiv), branch `main`, `data/*.json`: the four files `kyiv`, `kyiv-region`, `dnipro`, `odesa` answer 200 with `meta.schemaVersion` 1.0.0, today's key in `fact.data`, `lastUpdateStatus` `parsed`; `fact.update` was at most 17 hours old; cell values seen: `yes`, `no`, `first`, `second`. Queues with data today (`fact.data`) against names listed (`preset.sch_names`): Kyiv 60 of 120, Dnipro 18 of 48 (in both only the `.1` sub-queues), Kyiv oblast and Odesa 12 of 12. The premises setting offers only queues with data, so a Kyiv or Dnipro address of a `.2` queue cannot be chosen and has no line. `LICENSE` is MIT. One reading: freshness over days and schema stability were **not** measured for this repository.

### Measurement of `outage-data-ua` (#10379, layer 1 — no code)

Measured on 2026-11-14 ~15:00 (Kyiv) against `Baskerville42/outage-data-ua`, branch `main`, `data/*.json`, files read at the commit of `pushed_at` 2026-11-14T13:43Z. History window: commits touching `data/kyiv.json` from 2026-11-11T15:00Z to 2026-11-14T13:43Z. One host, one afternoon, one data set — the figures are a first reading, not a promise.

| Region file (`regionId`) | Affiliation | `lastUpdated` | `fact.update` (the operator's own stamp) | Queue columns |
|---|---|---|---|---|
| `kyiv` | м. Київ | 2026-11-14T13:36Z | 13.11.2026 21:47 | 120 (`GPV1.1`…`GPV60.2`) |
| `kyiv-region` | Київська обл. | 2026-11-14T13:36Z | 13.11.2026 21:46 | 12 |
| `dnipro` | Дніпро та обл. | 2026-11-14T13:36Z | 14.11.2026 15:06 | 24 |
| `odesa` | Одеса та обл. | 2026-11-14T13:36Z | 14.11.2026 05:54 | 12 |

- **Coverage: four files, not twenty-five.** The repository holds only `kyiv`, `kyiv-region`, `dnipro`, `odesa`. A region with no file has no line; it is not built for (owner 2026-11-14). The «compatible regional repositories» of the owner's answer were **not found or measured** here — until one is named and measured, coverage is these four. Kyiv city and oblast, the first-priority pair, are both covered.
- **Licence: MIT**, `LICENSE` of the repository, «Copyright (c) 2025 Alexander Tartmin», followed by an additional disclaimer that the data is republished from public sources «as is», with no guarantee of accuracy, completeness or timeliness. GitHub's API reports the licence as `NOASSERTION` because of that appended text, so the check is the file, not the API field. The MIT notice must be kept with the data: an attribution line («дані: outage-data-ua») in the product and the notice in third-party notices — to be done in layer 2 or 3, not decided here.
- **Poll freshness (`lastUpdated`, `lastUpdateStatus`).** 835 commits to `kyiv.json` in the 3-day window; median gap about 5 minutes; **one gap above 30 minutes** (48 min, starting 2026-11-11T20:12Z); none above two hours. All four files report `lastUpdateStatus.status = parsed`, `ok = true`, `code = 200`. So the scraper runs every ~5 minutes. A 10–15 minute platform poll is enough.
- **`lastUpdated` is NOT the schedule's freshness.** It stamps the scraper's run, which succeeds whether or not the operator published anything new. The operator's own stamp is `fact.update` (format `dd.MM.yyyy HH:mm`, Europe/Kyiv): for Kyiv it was 16 hours old at the time of the reading. **Rule (owner 2026-11-14):** the line is shown only if (a) `fact.data` holds the key of TODAY's date (the key is the Unix time of a local midnight; `1794607200` is 2026-11-14 00:00 Europe/Kyiv) and (b) `fact.update` is **not older than 24 hours** — a day's schedule is published the evening before, so 16 hours is normal. If either fails there is no line. `lastUpdated` is logged as the source's health and decides nothing.
- **`fact.data` holds only the current day** (one key in all four files). **Owner 2026-11-14: only today.** The line is shown on a class on its own day (date by Europe/Kyiv) and never for tomorrow; when the source starts to publish tomorrow, showing it is a separate decision, not guessed.
- **Schema stability.** `meta.schemaVersion = "1.0.0"`; the top-level keys (`regionId`, `lastUpdated`, `fact`, `preset`, `lastUpdateStatus`, `meta`, `regionAffiliation`), the keys of `fact` (`data`, `today`, `update`) and of `preset` (`data`, `days`, `days_mini`, `sch_names`, `time_type`, `time_zone`, `updateFact`) and the legend of cell values are **identical between the oldest commit of the window (2026-11-11) and `main`**. Three days is a short window, so this says the schema did not move in three days, not that it is stable. The cell values are `yes`, `maybe`, `no`, `first`, `second`, `mfirst`, `msecond` (hour split in halves); an unknown value must be treated as «no line», not as an outage.
- **Queue names differ by region.** The queue key is `GPV<n>.<m>`: Kyiv city has 120 columns (`GPV1.1`…`GPV60.2`), the other three 12–24. The premises setting cannot assume the six-queue model (1.1–6.2): it offers the region's own list, read from `preset.sch_names`.

**Verdict per region (layer 1):**

| Region | Verdict | Condition |
|---|---|---|
| `kyiv` | build | today's key is in `fact.data` and `fact.update` is within 24 h |
| `kyiv-region` | build | same |
| `dnipro` | build | same; the space's queue is chosen from `sch_names` |
| `odesa` | build | same |
| every other region | **do not build** | no file in the repository |

**What this measurement did not prove:** that the data matches what the grid operator actually does (the repository says so itself); freshness on a day when the operator changes the schedule late; behaviour over a week or at a day boundary (a midnight crossing was not observed); the regional repositories named in the owner's answer.

**Layer 2 (#10379) — how it is built.** One platform poll (`PowerSchedulePoller`, run by `PowerScheduleSyncWorker` every 15 minutes) reads the four region files and keeps the last good snapshot of each in memory (platform-global, never per studio; a restart shows no line until the first poll). A failed fetch or a file the parser cannot read (another `schemaVersion`, a missing key, an unparsable `fact.update`) keeps the held snapshot; the reader's 24-hour rule then retires it. Cell values: `no` is the hour off, `first` / `second` the first / second half hour off; `maybe`, `mfirst`, `msecond` are a POSSIBLE outage and are not a window; any other value leaves that queue out of the day (no line for it), never reads as «light». `PowerOutageWindowReader.WindowsFor(region, queue, date)` applies the rule above and returns nothing when any condition fails. Nothing here raises an event, creates a notification or touches a slot. Behind `Release.Integrations.PowerSchedule` (the worker checks it on every tick; on at staging, off at prod and demo). The queue setting and the line come in layer 3 and wait for their boards.

## Layer 1 of #10378 — how the adapter and the held state are built

- **Port.** `IAlarmSignalSource` (`Provider`, `ReadAsync` → *snapshot* · *unchanged* · *failed*). A failure is a result, never an exception and never an empty snapshot. Exactly **one** adapter is read per poll — the one named by `Integrations:AirAlarm:ActiveSource` (default `alerts.in.ua`); the others are not asked and not compared. A name no adapter answers to reads nothing.
- **Adapter.** `AlertsInUaSource`: one `GET /v2/iot/active_air_raid_alerts.json`, token in `Authorization: Bearer` only, `If-Modified-Since` from the last `Last-Modified` (a `304` is *unchanged*), observed time = the response's `Last-Modified` or, without it, the read time. `401`, `403`, `429`, `5xx`, a timeout, a missing token or a body that is not a region string are *failed*. The token is read from `Integrations:AirAlarm:AlertsInUa:Token` (an environment variable `Integrations__AirAlarm__AlertsInUa__Token` on a stand), is never logged and never in a URL; with none configured nothing is asked and the missing token is logged once.
- **Region string.** `N` and `P` are no alarm for the unit, `Y` yellow, `R` red, a space is a UID with no unit (left out, not read as quiet); any other character makes the whole body unreadable. Bare and JSON-quoted bodies are both accepted until a real response is recorded.
- **Held state.** `RegionAlarmState` (platform-global, key `(provider, region id)`, `level` None=0 · Yellow=1 · Red=2 by ordinal, observed time, row version on `xmin`) and the inbox `AlarmSignalInboxEntry` (key `SourceEventId`, the hash of provider, region, level and observed time). A unit never seen otherwise than quiet has no row.
- **Reconciliation.** `AlarmSignalReconciler` compares the snapshot with the held state and records only what differs: an unchanged poll writes and emits nothing; a unit absent from the snapshot is left as it was (silence is not a clear); a signal older than the held one by observed time is dropped; the state, its inbox entry and the `RegionAlarmChanged` event leave in ONE transaction (the outbox), and an inbox entry that already exists rolls the whole batch back. Two instances changing one unit: the second loses on the row version and the next poll compares again.
- **Event.** `RegionAlarmChanged(SourceEventId, Provider, RegionId, Level, PreviousLevel, ObservedAtUtc, ReceivedAtUtc)`, `IsActive` only for red. It is a platform fact with no tenant. Nothing consumes it yet: the fan-out to spaces is layer 3 (after the binding of layer 2), and no notification of any kind is created here.
- **Poll.** `AirAlarmPollWorker` every 15 s by default (`Integrations:AirAlarm:PollInterval`; four a minute against the provider's 8–10 soft and 12 hard limit), behind `Release.Integrations.AirAlarmSource`.
- **Not in this layer, and why.** (1) The `siren.pp.ua` adapter: its response fields were not read and it has no terms (see above), so there is nothing to build it from; the port, the one-active-source selection and the reconciler are what it plugs into, and it is built when a response is recorded and the author's or upstream's word is in. (2) The real-token measurement: no token. The recorded fixtures of this layer are the documented characters, not a recording.

**Layer 3 (#10379) — the queue and the line.** The premises' queue is one nullable value on `PlaceCharacteristics` (`PowerOutageQueue`, the source's own key such as `GPV3.1`, ≤ 32 characters of letters, digits, `.`, `-`, `_`; blank clears it; Platform module, tenant-owned, event `PowerOutageQueueUpdated`), set in step 3 of the premises wizard and read by the class sheet. **The region a premises reads is decided by its CITY** (`ICityReference` resolves the free-text locality; `PowerScheduleRegions` maps Київ, Дніпро, Одеса to their files): the address carries a city and no oblast, so **the Kyiv-oblast file cannot be reached by any premises yet** — the owner's «Kyiv city and oblast first» is met for the city only, and the oblast needs an address that names it. The field is offered only when the region's schedule is held; the line is shown on a class when the day is today, the operator's stamp is within 24 hours and a window of the queue overlaps the class; an online class, and a person who attends a hybrid class online, get none. Specs: `docs/ui/components/EventDetail/spec.md`, `docs/ui/pages/practitioner/venues/spec.md`.

**Layer 3 of 5 of #10378 — the space's choice and the region.** `SpaceAlarmSource` (Integrations, tenant-owned, key `TenantId`, `Mode` Map=0 · Manual=1 by ordinal, row version on `xmin`, event `SpaceAlarmSourceChanged`) is the ONLY per-space part: **no row means the map**, choosing the map first writes nothing. **The region is not stored: it is read from the space's address each time** (`AlarmRegions`: the city that `ICityReference` resolves from the free-text locality → the provider's UID). **Only the OBLAST is known** (the UIDs of oblasts and Kyiv city are the ones the provider's page lists; raion and hromada UIDs are in its own spreadsheet, not machine-readable here): a space is read against its oblast, which can only over-report, and **Kyiv city (31) is a unit of its own, not part of Kyiv oblast (14)**. A city the table does not know has no region, so no map — the space is by hand in fact. The status of the source (`IAlarmSourceHealth`, in memory: last successful read, failing since) is fed by the poll and shown in the space's sheet; **with no token the source reads «недоступне»**, which is true. Nothing here fans a signal out to spaces: that is the next layer.

**Answers to the three limits of layer 3 (2026-11-14, on #10401):**
1. **The queue picker** is a picker sheet (board `AmenEditQueueSheet`): «Не вказувати» first, the region file's queues in numeric order (Kyiv: 60, measured 2026-11-14) with **today's outage windows as each row's second line**, a number search at the top, the hint where the number is found. It replaces the «Поруч» vocabulary borrowed in #10401.
2. **The region is the space's resolved region, not its city.** One answer for both features: the coordinates of the address resolve to the units that contain them (the alarm binding of #10378 layer 2 — the «Регіон» row of `AlarmSource`), and the power file follows that oblast — Kyiv city → `kyiv`, Kyiv oblast → `kyiv-region`, Dnipropetrovsk / Odesa oblast → their files only where the measurement shows the file covers the space's locality (otherwise no queue is offered). `PowerScheduleRegions.RegionOfCity` is replaced by a lookup from that resolved region; until the binding exists, a Kyiv-oblast space stays without a queue, as now. No new address field is asked of the person.
3. **A person attending a hybrid class online sees the line too** — the broadcast leaves the hall, so an outage there is theirs to know; the generator line tells them whether it matters. A class that is online only (no premises, no queue) has no line.

## Failure and duplicate-signal behaviour

| Case | Behaviour |
|---|---|
| Same change delivered twice (a retry, a poll overlap, a push plus a poll) | Dedupe on `SourceEventId` in an inbox (`integration-guidelines.md` → Event consumption). The second delivery is a no-op. |
| Out-of-order delivery (a `Cleared` arrives before the `Active` it ends) | Apply by `ObservedAtUtc`, never by arrival order; a change older than the state already held for that region is dropped and logged. |
| FlowOS restarts, or was down while the state changed | On start and on a timer, **reconcile**: read the provider's current snapshot and compare with the held state, instead of trusting that no event was missed. |
| Provider unreachable | The source shows «недоступне» in settings; no state is guessed. The manual signal remains. |
| A `Cleared` is never received | **Owner 2026-10-28:** after **3 hours** the host gets an action item «Потребує дії · відбій не надійшов · Завершити тривогу». **The alarm is never removed automatically** — only the host ends it (or a real `Cleared` arrives). Until then the class stays in `Alarm`, protected from `Abandoned` (DEC-229 item 6); reconcile (above) still applies. |
| A false or flapping signal | Not filtered by FlowOS; the rule is applied to what the source says. A short-lived `Active` that clears inside the threshold costs a pause, not a move. |
| Two sources disagree | Out of scope while there is one provider. **A manual alarm is ended only by a manual «Відбій»** — the map's `Cleared` does not end it: the person who declared it decides (owner 2026-11-14, «ок»). |

## Security and privacy

The signal is public information and carries no personal data. The provider token is a platform secret held in the platform's secret store, never in a tracked file and never per tenant. The adapter makes one provider call per poll, not per tenant, so a tenant cannot influence provider traffic.

**Oblast level first (2026-11-14, on #10403).** Raions and hromadas need the provider's UID table, which is published as a Google sheet, not as an API. Until it is imported, a space resolves to its oblast (and Kyiv city, UID 31, apart from Kyiv oblast, UID 14) and reads the IoT string at that level: `A` → the space is in Alarm; `P` (part of the oblast) → the yellow quiet line, never Alarm — the space may or may not be inside the active part, and a yellow line says exactly that. Importing the table once into a checked-in data file (with a test that pins a few UIDs against the provider's page) is its own layer; the coordinates → raion/hromada lookup comes with it.

**The consumer's window (proposed 2026-11-14 — ratified by the owner's approving review of this PR).** The consumer is a once-a-minute reconcile sweep (a technique choice, like `AlarmTransferSweeper`): it survives a restart and picks up a class that starts mid-alarm. A class is **in the window** when it is running now or starts within **60 minutes**; a class that enters the window while the alarm is active **is put into Alarm** then (its own `EnteredAtUtc`, DEC-273). The yellow line (`MainAlarmNear`, `ActualAlarmNear`) is shown on the same window: on a page that lists a class of the space that is running or starts within 60 minutes while the space's oblast reads `P`.

**Built as layer 5 of 6 of #10378 — the yellow line.** `P` (partial: something inside the unit) is stored as `AlarmLevel.Partial` (appended, = 3) and `Y` as `Yellow`; both are a quiet line and never an alarm, and `IAlarmStateReader` returns them together as the yellow regions. `AlarmNearPolicy` (Web) decides the line: a page that lists a class of a space that is running now or starts within 60 minutes (not in an alarm, not cancelled, not a draft, not moved, not online), while the space's oblast reads yellow or partial, the space did not choose «Лише вручну» and its region is NOT red (a red region is an alarm: the class card speaks, not the line). The text is «Тривога в частині {region in the genitive} · заняття за розкладом» (`AlarmRegion.Genitive`: «Києва», «Київської області»), one amber dot, nothing to press. It stands in two places: under the title of «Актуальне» (`ActualAlarmNear`), and over the space's «Розклад» **outside the scroller** (`MainAlarmNear`: the list centres on now, and a line inside it is scrolled away on a phone). A failing read is no line. Feed items carry `SpaceId` for this: `StudioTenantId` is set only by «Простори» and means something else.

## The manual signal

Owner 2026-10-28, by canon: **«Тривога» / «Відбій» by hand may be pressed by the owner of the space and by its administrators** (the people of the space with access to its settings). **The platform operator may not.** The manual signal travels the same path as any source: `Provider` = manual and the space's own region, so everything downstream treats it like any other.

**Built (layer 6 of #10378).** `AnnounceSpaceAlarmHandler` feeds one reading to the same `AlarmSignalReconciler` the poller uses: `Provider` = `manual`, `RegionId` = the space's id, `Red` for «Оголосити тривогу», `None` for «Відбій». The held row carries `ActorName` (≤128, only while the alarm is in force), read from the person's own profile, so the sheet says «оголошено: …» (neutral wording, not the board's «оголосила»: the name is all that is known about the person). The row is held per space apart from every map provider, so **a map that clears never ends a manual alarm** — only a manual «Відбій» does (the 3-hour «відбій не надійшов» action item is a later layer, and waits for its board). The key lives in the dock of the settings sheet, shown only to people with the Host role of the space (owner and administrators), in both modes; there is no confirmation and no notification (DEC-266).

## Delivery

When built, the feature is gated by a default-off release flag `Release.Integrations.AirAlarmSource` (the name is final: owner 2026-11-14, in one style with `Release.Integrations.PowerSchedule`; `Release.Alarm.Source` in an earlier message was a slip), per `docs/process/feature-flags.md`: introduced default-off with the first adapter slice (layer 1 of #10378), enabled by the owner, removed after. #7347, the consumer side, is closed: the `Alarm = 4` status and the space rule exist, and the consumer of `SpaceAlarmChanged` is layer 3 of #10378.

## Decided by the owner, and what is still open

| # | Question | Answer (owner 2026-10-28) |
|---|---|---|
| 1 | Which provider, and is its licence acceptable? | **Owner 2026-11-14:** `alerts.in.ua` is the primary source; the token request is filed (the owner's). Ukraine Alarm through `siren.pp.ua` is kept as the **second adapter**, a fallback behind the same port — its terms are confirmed before it is switched on. See *Sources chosen (2026-11-14)*. |
| 2 | Does an alarm in a containing oblast or raion count for a space in a hromada? | Yes: any containing unit; the narrowest never cancels a wider one. |
| 3 | An alarm with no `Cleared`? | After 3 h an action item «відбій не надійшов · Завершити тривогу» for the host; never removed automatically. |
| 4 | DEC-266 or the notification sentence of DEC-229 item 7? | DEC-266. The notification sentences of DEC-229 item 7 and DEC-227 A2 are marked *Superseded by DEC-266*; the notification of the new time stays. |
| 5 | Who may press the manual signal? | The owner of the space and its administrators; not the platform operator. |
| 6 | The yellow level (an alarm in a neighbouring region)? | **Owner 2026-11-14:** shown only — a quiet line, never `Alarm`, never the space's rule. |
| 7 | Power-outage schedules? | **Owner 2026-11-14:** information only, from free open data (`outage-data-ua`); no paid source (`alerts.energy` needs a subscription). See *Power schedules (information only)*. |

## What this issue delivers

Definition of done of #7348: this design note (provider options, region mapping from the space address, failure and duplicate-signal behaviour, the event contract). The consumer side is #7347. No code is merged by #7348.

> **DEC-447 (2026-12-25):** the `siren.pp.ua` fallback is dropped (no published terms of use); `alerts.in.ua` is the only source.
