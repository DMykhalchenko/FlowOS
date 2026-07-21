# Closing form (`/me/reflection/{OccurrenceId}`) — page spec

| field | value |
|---|---|
| **Route** | `/me/reflection/{OccurrenceId:guid}` — retained for continuity (the feed item and every old link already point here); the surface it serves is now the **closing form**, not the reflection-only decision. A route rename is deliberately deferred — see *Open questions*. |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/TrustReflectionPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — a **gate form** (§4a), one decision per step |
| **Mockup** | `./mockup.html` |
| **Эталон** | page-canon §8a "Closing form" |
| **Status** | canon **approved as drawn** (Danylo 2026-07-21, owner ruling B): route `/me/reflection` kept; the presence gate is shown as a light "confirm" when the host already marked. Code pending the post-seal self-attest domain path, co-designed with #3142/#3088 |

## Purpose

**One post-class visit where a participant confirms they were there AND moves trust — superseding the reflection-only `/me/reflection` (#3144).** Owner ruling B (Danylo, 2026-07-21): because the epic seals classes **on the clock** (auto-seal via timeout, #3142), a participant reaches this surface **after** the act is already sealed, so presence is confirmed **retroactively here** rather than assumed settled by someone else beforehand. The surface therefore has two gates in sequence — **presence, then trust** — because trust on a class you were not at is meaningless, and the trust-signal domain already refuses a signaller who is not a Present part (`act.signaller_not_participant`).

This replaces #3088's split: `ConfirmOwnPresence`/`DeclineOwnPresence` shipped as domain/application with no UI, and presence + trust lived on two separate acts (the host's roster sheet, then this reflection surface). The closing form is the single place a participant settles both.

### Domain dependency (co-designed with #3142/#3088, aggregate territory)

The presence gate is a **post-seal self-attest**, which the aggregate does **not permit today** — `ConfirmOwnPresence` calls `EnsureOpen()` and throws `act.occurrence_already_sealed` once sealed (`ActOccurrence.cs:474`). B requires extending the aggregate to accept a self-attest after seal. The open domain question (settled with Tesseract, not in this UI spec): is a post-seal self-confirm a **corroboration** of the sealed record, or a distinct *"I was there, though the host did not mark me"* state, and how it interacts with `PresenceDisputed`. This spec describes the UI surface; it does not legislate that semantics. The UI is stable across either outcome — the participant answers *were you here?* the same way whichever the domain records underneath.

## The flow — two gates, one visit

1. **Recap** (always shown, unchanged from the reflection surface): four line-rows — **time · teacher · studio · «Присутні»**.
2. **Presence gate (NEW)** — «Ви були на цьому занятті?» with two ghost buttons: **«Так, був/була»** (→ `ConfirmOwnPresence`, post-seal self-attest present) and **«Ні, не був/була»** (→ `DeclineOwnPresence`, self-attest absent).
3. **Trust gate** (the existing reflection, reached **only** after a confirmed presence): «Чи змінила ця подія вашу довіру?» → only on «Так», per-edge Strengthened/Weakened.
4. **Done**.

## The recap — and where each row's number comes from

Four line-rows: **time** · **teacher** · **studio** · **«Присутні»**. The first three are Scheduling's (`IEventDetailClient`, keyed by the act's `SlotId`) — it owns when the class was, who taught it, and where.

**«Присутні» is the act's own count, never Scheduling's booking count** (#2598). It is the number of participants with `Role == Student` and `Fulfilment == Present` on the `ActOccurrence` itself, carried on `OccurrenceAwaitingReflectionDto.StudentsPresent`.

- A **booking** is an intention someone declared beforehand; a **part** is what actually happened. They are different numbers and only one of them is true about the act. A screen that opens by telling you it was not paying attention has already answered the question it is asking.
- The **teacher is not an attendee of this row**: they are named in their own row directly above it. Counting them here would name the same person twice.
- Someone expected who never arrived (`Fulfilment == NotFulfilled`) is not present and is not counted.

## Behaviour

- Loads via `ITrustReflectionClient.GetAsync`; a `null` model (already closed, or the ~24h window elapsed) shows a plain "nothing to process" message with a link back to Стрічка — **not** an error state.

### Step 1 — Presence (`Presence`)

- «Ви були на цьому занятті?» with two ghost buttons.
- **«Так, був/була»** → `ConfirmOwnPresence` (post-seal self-attest present). Advances to the trust gate `Ask`. If the host **already** marked this participant present, the framing is a lighter **corroboration** — «Підтвердьте, що ви були» — because they are confirming a record, not creating one (see the domain co-design note; `ParticipantPart.SelfAttestPresent` preserves `RecordedBy`, so host-mark + self-attest is the corroborated state, not a collapse).
- **«Ні, не був/була»** → `DeclineOwnPresence` (self-attest absent). Ends the flow at `Done` with a plain "recorded — you marked yourself absent" message. **No trust gate** — you cannot move trust for a class you have just said you did not attend, and the domain would refuse the signal (`act.signaller_not_participant`) anyway.
- The presence answer writes immediately (it is a domain fact, not a draft), so a participant who confirms present and then abandons the trust gate has still settled presence — the two gates commit independently.

### Step 2 — Trust `Ask` (reached only after a confirmed presence)

- «Чи змінила ця подія вашу довіру?» with two ghost buttons, «Ні, без змін» and «Так, змінила».
  - «Ні, без змін» writes **nothing** for trust — jumps to `Done`. §8a's "neutral = not answering": silence and an explicit "no change" both write zero trust signals, by design. (Presence has already been recorded in Step 1 — "no trust change" does not undo it.)
  - «Так, змінила» advances to `Answer`.

### Step 3 — Trust `Answer`

- One row per trust edge (**teacher, space/host — never student↔student**, §8a/DEC-042); each edge has an independent **Strengthened/Weakened** toggle pair. Clicking the active direction again clears it to neutral.
- Saving (`OnSave`) issues one `Client.IssueAsync` call **per edge with a non-null choice** (attendance signal + ledger append — the same single-sourced move the reflection surface already made; the closing form must **not** build a parallel trust path). An edge left neutral writes nothing for that edge.
- The privacy guarantee is stated inline as static copy on the answer step: «Приватно — тільки ви це бачите. Без чисел і зірок; отримувач не дізнається.»

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton hero + two skeleton rows, `aria-busy`. |
| not-found / window-closed | Distinct plain message + a "До стрічки" link — model is `null`, no retry (the window is genuinely closed or already settled). |
| partial failure (load) | Plain error text + a "Спробувати знову" retry link — same pattern as `../event/[SlotId]/`. |
| presence pending | The tapped presence button shows an in-flight ellipsis; both are disabled until the self-attest commits. |
| presence declined | `Done` with "recorded — marked absent"; the trust gate is never shown. |
| mutation pending (trust) | `_busy` disables Save; the Save key's label switches to an ellipsis. |
| mutation success | `Done` shows a check + a message that varies by outcome ("presence recorded" / "no change recorded" / "thank you, N signals saved") + a "До стрічки" link. |
| mutation failure | `_notice` inline text; the page stays on the current step so choices aren't lost. |

## Reconciliation with #3110

`TrustReflectionFeedSource` emits a `TrustReflectionFeedItem` — "the door to the trust form" — that displaces an attended booking row in «Актуальне» and, on tap, routes to `/me/reflection/{OccurrenceId}` (`FeedPage.razor:1433`). Under B this door now opens the **closing form**, so:

- The route is retained, so `FeedPage.razor`'s `NavigateTo` and the feed item need **no change** — the same URL now serves the closing form.
- The feed item's *appearance* (a pending-close row) still reads correctly: it is the row for an act awaiting the participant's close, whether that close is presence, trust, or both.
- Because presence is now settled **on** this surface (not assumed pre-seal), the feed item should surface for a sealed act whose participant part is **still unsettled by that participant** — not only when a trust edge is pending. That widening of the feed source's selection is a code concern for the implementation PR, noted here so the surface and its door agree.

## Resolved at sign-off (Danylo, 2026-07-21)

- **Route name — KEEP `/me/reflection`.** Not renamed to `/me/close`; the route stays for continuity (the feed item already points here), the surface it serves is the closing form.
- **Corroboration framing — SHOW the presence gate as a light "confirm".** When the host already marked the participant present, the gate is not skipped: it reads «Підтвердьте, що ви були», so the participant always sees one coherent close and their confirmation is recorded as their own corroborating self-attestation.

## Discrepancies / backlog

- Shares the hero/info-row visual vocabulary as `../event/[SlotId]/` under a different CSS prefix (`tr-*` vs `ev-*`) — a near-duplicate presentational pattern to fold into one shared component when the consolidation reaches this area (not a page-spec-level fix).
