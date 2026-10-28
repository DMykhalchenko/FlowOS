# External Air-Alarm Source Blueprint

Trace IDs: D16-A2, DEC-229, D23-I3, DEC-260
Issue: #7348 (parent #7286)
Related: DEC-266, DEC-359, DEC-227, DEC-273, `integration-guidelines.md`, `integration-ownership-blueprint.md`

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
| Manual signal | An operator or the space's owner presses «Тривога» / «Відбій» | No external dependency; the degraded path when the provider is down | Not a source on its own; a late human is worse than a feed |

**Recommendation to put to the owner:** one provider behind a single port (`IAlarmSignalSource`), starting with one API option, and the manual signal as the fallback that always exists. The port keeps a second provider a one-adapter change.

## Region mapping from the space's address

The space already carries what is needed: `Tenant.Coordinates` (a `GeoCoordinates?`), `StreetAddress`, `AddressLocality` (DEC-229 item 9 keeps one address per space).

1. At set-up, resolve the coordinates (fallback: the locality) to the provider's region identifier and **store the result with the region's display name** on the space's `SpaceAlarmSource`. The mapping is computed once, not on every signal.
2. The owner sees the resolved region in «Джерело сигналу» and can correct it. A wrong silent mapping is worse than none, so what the space listens to is always visible.
3. The mapping is recomputed when the space's address changes, and the owner is told it changed.
4. A space with no address or coordinates has **no source**: status «не налаштовано», nothing is paused, and the settings row says why.
5. Granularity is the provider's: a region id may be an oblast, a raion or a hromada. Whether an alarm in a containing oblast counts for a space in a hromada is an owner decision (open question 2).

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

The consumer (Task #7347, not this one) does, on `SpaceAlarmChanged { Active }`:

1. Read the space's rule through the BuildingBlocks port that Platform implements (`ShelterAlarmOutcome`, threshold, note).
2. For each class of that tenant that is running or about to start in the alarm window, `EnterAlarm` — for **all three** outcomes, since «Продовжуємо на місці» also shows the banner. **The consumer must skip, not fail, on a class the aggregate refuses:** `EnterAlarm` accepts only a class open for booking that has not ended, and throws `schedule.slot_not_open_for_alarm` for a draft or a paused class and `schedule.slot_already_ended` for a finished one; an exception inside an outbox handler becomes a retry or a dead letter, so one such class would stall the whole space. A class already in `Alarm` is a no-op by design (a repeated signal is not an error). Whether a **paused** class under an alarm should change state is a question for the owner (today a pause stays a pause).
3. `PauseAndShelter`: if the alarm outlasts the threshold, the class becomes «перенесено, час уточнюється» and an action item reaches the host («Потребує дії · оберіть новий час», with the hint «той самий час через тиждень, якщо зал вільний»). Bookings and payments stay.
4. `Cancel`: the class is cancelled as a transition out of `Alarm`.
5. On `Cleared`: `EndAlarm` for classes still in the episode.

**Notifications.** The text of DEC-229 item 7 says the booked "get the route". DEC-266 (ratified later, 2026-10-13) says FlowOS never announces an alarm and "the banner is quiet, never a notification", and DEC-260 repeats that there are no alarm notifications. This note follows DEC-266: the route to the shelter is the banner line («укриття 3 хв»), not a message. The issue text predates it; open question 4 asks the owner to confirm so the older sentence can be retired.

## Failure and duplicate-signal behaviour

| Case | Behaviour |
|---|---|
| Same change delivered twice (a retry, a poll overlap, a push plus a poll) | Dedupe on `SourceEventId` in an inbox (`integration-guidelines.md` → Event consumption). The second delivery is a no-op. |
| Out-of-order delivery (a `Cleared` arrives before the `Active` it ends) | Apply by `ObservedAtUtc`, never by arrival order; a change older than the state already held for that region is dropped and logged. |
| FlowOS restarts, or was down while the state changed | On start and on a timer, **reconcile**: read the provider's current snapshot and compare with the held state, instead of trusting that no event was missed. |
| Provider unreachable | The source shows «недоступне» in settings; no state is guessed. The manual signal remains. |
| A `Cleared` is never received | The risk is a class stuck in `Alarm` (and, by DEC-229 item 6, protected from `Abandoned`). Mitigations: reconcile (above) and a manual «Відбій» by the host. A maximum duration after which an alarm is treated as unknown is an owner decision (open question 3). |
| A false or flapping signal | Not filtered by FlowOS; the rule is applied to what the source says. A short-lived `Active` that clears inside the threshold costs a pause, not a move. |
| Two sources disagree | Out of scope while there is one provider; the manual signal does not override a provider's `Cleared` unless the owner decides it should. |

## Security and privacy

The signal is public information and carries no personal data. The provider token is a platform secret held in the platform's secret store, never in a tracked file and never per tenant. The adapter makes one provider call per poll, not per tenant, so a tenant cannot influence provider traffic.

## Delivery

When built, the feature is gated by a default-off release flag (working name `Release.Integrations.AirAlarmSource`), per `docs/process/feature-flags.md`: introduced default-off with the first slice, enabled by the owner, removed after. It depends on #7347 for the consumer side and on the owner's answers below for the provider and the granularity.

## Open questions for the owner

| # | Question | Blocks |
|---|---|---|
| 1 | Which provider, and is its commercial-use licence acceptable? (Needs the confirmation pass above.) | the adapter |
| 2 | Does an alarm in a containing oblast or raion count for a space in a hromada, or only the narrowest unit that contains the space? | region mapping, false pauses |
| 3 | Should an alarm with no `Cleared` for a long time (how long?) be treated as unknown and offered to the host to end manually? Not only a source policy: with layer 1 of #7347 the only exits from `Alarm` are `EndAlarm` and `Cancel`, so until the threshold-and-move rule of layer 3 exists a missed `Cleared` leaves a class in `Alarm` indefinitely, and a maximum duration is also the safety net for that layer. | stuck-in-`Alarm` classes, layer 3 of #7347 |
| 4 | Confirm DEC-266 wins over the "notifications" sentence of DEC-229 item 7. | consumer behaviour |
| 5 | Who may press the manual «Тривога» / «Відбій» — the owner of the space, any administrator, or the platform operator? | the manual path |

## What this issue delivers

Definition of done of #7348: this design note (provider options, region mapping from the space address, failure and duplicate-signal behaviour, the event contract). The consumer side is #7347. No code is merged by #7348.
