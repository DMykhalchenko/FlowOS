# Closing form (`/me/close/{OccurrenceId}`) — page spec
> **D20 (DEC-245, owner 2026-10-12) — built in #9482 (layer 3).** The page is a sheet: `/me/close/{OccurrenceId}` only redirects to `/me/feed?close={OccurrenceId}`, where `FeedPage` opens `src/Web/FlowOS.Web.UI/Components/Shared/TrustReflectionSheet.razor` over «Актуальне» (boards `Reflect`, `ReflectDark`, `ReflectNo`, `ReflectPresence`, `DeskReflect`). The commands (`ConfirmOwnPresence`, `SelfAttestAfterSeal`, `IssueTrustSignal`) are the same, the window is 48 h from `ExpectedEndAt` and is shown as the subtitle «вчора, 19:00 · змінити можна до вт, 20:15». One question at a time: presence only when the participant was not marked («Вас не відмітили. Ви були на занятті? Так, був(-ла) · Ні»), then «Чи вплинуло заняття на довіру? Ні · Так» (default «Ні», creates no signal), and after «Так» a table — one row per person or space, circles «Зміцнило» / «Послабило», a second tap clears. The one key is «Готово» in the shell dock (`EnterOver`); «Пізніше» is the sheet closing (swipe, scrim, Esc). The page-shaped description below (recap rows, ghost buttons, `Done` screen, «Приватно…» plate) is history: where it differs from the boards, the boards and this note win.

> **In the app (net11 3.9g, #13864 — boards `Reflect`, `ReflectNo`, `ReflectPresence`, `ReflectDone`, `ReflectDoneNext`).** The same component over the list of the app, from the row of «Потребує дії» or by the address. The app has no dock, so «Готово» is the foot of the sheet. The phone's «back», the swipe and the scrim leave the question open. «Записатися» of the next class opens that class in the app; nothing is booked by itself.

> **An answer ends the question (#13699).** «Готово», with «Ні» or with «Так» and any number of rows marked, and «Ні» to the presence question all store that this person finished the reflection (`FinishReflection` → `ActOccurrence.FinishedReflections`: who and when, never what). The form and its «Потребує дії» row do not come back for that person, and the other participants are asked as before. «Ні» still creates no trust signal (D20-T5). Closing the sheet without an answer stores nothing, so the row stays until the window ends.

| field | value |
|---|---|
| **Route** | `/me/close/{OccurrenceId:guid}` (Danylo 2026-07-21). `/me/reflection/{OccurrenceId}` **redirects** to it (`ReflectionRedirectPage.razor` — old links, the #3110 feed item) and is retired as a live surface — the surface is the closing form, not a reflection. |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Student/TrustReflectionPage.razor` — repurposed to the closing form and moved to the `/me/close` route (`#3155`, shipped 2026-08-06); a redirect page (`ReflectionRedirectPage.razor`) keeps `/me/reflection/{id}` working. **The file/class name is deliberately NOT renamed** (#4633) — the code-side migration this doc once described as pending is done except for the cosmetic rename, which this documentation-only task chose not to force through the client/feed-source/feed-item names (`TrustReflectionClient`, `TrustReflectionFeedSource`, `TrustReflectionFeedItem`) it would also have to touch; a future PR may rename them together if it's worth the diff. |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — a **gate form** (§4a), one decision per step |
| **Board** | `canvas/Reflect.html`, `canvas/ReflectNo.html`, `canvas/ReflectPresence.html`, `canvas/ReflectDone.html`, `canvas/DeskReflect.html`, `canvas/ReflectDark.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §8a "Closing form" |
| **Status** | **shipped** (Danylo 2026-07-21, owner ruling B; route/gate refined after the general sign-off, newer+specific wins): route `/me/close` (redirect from `/me/reflection`); the presence gate is **skipped straight to trust when the host already recorded the participant present** (the host is the arbiter — no re-asking). The post-seal self-attest domain path (#3155, co-designed with #3142/#3088) shipped 2026-08-06. |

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

- **Who the form is for, and when (owner rulings 2026-10-02, #6849).** Every participant of an event can influence trust — a student on the teacher and the studio, a teacher on the students and the studio, the studio on the teacher and the students — and the domain already models exactly this set (`ActOccurrence.PendingReflectionEdgesFor`: every Present co-participant, never yourself, never student↔student, minus signals already issued and dormant pairs). The one exception: a teacher who also holds the host role has no studio of their own to reflect on, and by construction gets no edge from themself.
- **Trust changes only for an event that has ENDED (sealed, inside the reflection window) AND had participants.** An event with nobody Present besides the reader gives nobody a trust change — a teacher alone at their own class has nobody to reflect on. Two consequences:
  - **No notification.** `ClassClosedNotificationAdapter` does not prompt a recipient to `/me/close/{OccurrenceId}` unless at least one *other* part is Present at send time (the seal hands the port the Present actors; the same «Present, not yourself» predicate the domain uses).
  - **No feed door.** `TrustReflectionFeedSource` offers no row for it either (#6854): the pending-reflection query's self-attestable arm and the joinable-booker arm both require a Present co-participant, via the one `ActOccurrence.HasPresentCoParticipantOf` predicate the page itself uses — a row that led to the «nothing to process» page would be a dead-end door.
  - **No form.** For such an occurrence — reached by an old link or a typed URL — the page does not offer the Ask question or the trust step: it is the plain *«nothing to process»* state below (one sentence, one way out, «До стрічки»). The same state covers a Settled reader whose Present co-participants leave no edge to give (only other students, or every edge already signalled): the Answer step is **never reachable with zero edges**.
- **Edge wording per subject** (a teacher or studio reflecting on a *student* needs a third label next to «the teacher» / «the studio»: the student's own display name, worded «about this person») is a follow-up to #6849, tracked in the issue; until it lands the page renders a Student-subject edge with the host wording.
- Loads via `ITrustReflectionClient.GetAsync`; a `null` model (already closed, the reflection window elapsed, or nobody else was Present — see above) shows a plain "nothing to process" message with a link back to Стрічка — **not** an error state. The window is **48h from the class's `ExpectedEndAt`** — the existing `ActOccurrence.ReflectionWindow` (#2599/#3088), deliberately shared so the closing form and the trust reflection are one "after the class" period, not two. (Do not confuse this with #3142's separate ~24h auto-open **lookback** — `ClassLifecycleOptions.LookbackWindow`, which governs how fresh a start is to auto-open, not how long the closing form stays reachable.)

### Step 1 — Presence (`Presence`) — **shown only when the participant's presence is unsettled**

The gate is **skipped entirely** when the host has already recorded this participant **Present** (Danylo 2026-07-21): the host is the arbiter, their record stands, and re-asking would invite the participant to re-litigate a settled fact. Such a participant lands straight on the trust `Ask`. The gate is shown only when presence is **the participant's to settle** — a Pending part, a part a **timeout** recorded `NotFulfilled` (no one confirmed), or a Present part that is an **uncorroborated host-marked walk-in** (below).

**Third unsettled case — walk-in corroboration (#4068, follow-up to #3256/#3241).** A walk-in the host adds mid-class (no booking behind them) is already `Present`, but its trust edges stay **dormant** (§`IsUncorroboratedHostMarkedWalkIn`, #3089/#3241 anti-gaming: a walk-in's host-mark is the sole source *and* the beneficiary, unlike a booked student's, whose booking is independent evidence). So this is the one Present case the skip rule above does **not** cover — routing it straight to `Ask` would show an empty trust step (no edges to answer) and never wake the edge. `ActOccurrence.IsWalkInCorroborableBy` is the gate; reuses the **identical** presence-gate UI («Ви були на цьому занятті?», same two buttons) — the question already reads correctly for a walk-in — wired to `CorroborateWalkInAfterSeal` instead of `SelfAttestAfterSeal`/`JoinBySelfAttest`. «Так» flips the part's evidence to `Corroborated`, which wakes its edges, and the flow advances to `Ask` exactly as the other two cases do. «Ні» is the same terminal no-op as the other two cases — the walk-in stays dormant, permanently (fail-safe, owner ruling Danylo 2026-07-22 on `CorroborateWalkInAfterSeal`).

- «Ви були на цьому занятті?» with two ghost buttons.
- **«Так, був/була»** → the post-seal self-attest (#3155):
  - holds a **timeout-recorded `NotFulfilled`** part → **`SelfAttestAfterSeal`** raises it to Present (self-attested);
  - holds **no part at all** (auto-opened occurrence, #3142 lays only a Pending Host part) → **`JoinBySelfAttest`**, after the Web layer verifies they hold a confirmed booking for the slot; the aggregate creates their Present part from that verified booking — never pre-populated at open (avoids #2719's instructor-actor trap).
  - Either way advances to the trust gate `Ask`. `act.already_present` / `act.part_already_exists` are treated as success (idempotent).
- **«Ні, не був/була»** → a **terminal UI no-op** (Tesseract/#3155, finalized 2026-07-21): it calls **no domain command** and ends the visit at `Done`. There is nothing to write — a timeout-recorded `NotFulfilled` already states the absence («Ні» merely agrees with it), and a participant with no part simply does not join. **No trust gate** — you cannot move trust for a class you have just said you did not attend.
- **A host-recorded `NotFulfilled` is never raisable here** — that is the host's word (a no-show mark or arbiter resolution), and self-attest does not override the judge (provenance decision, Danylo 2026-07-21; `#3155` adds the `{Timeout|Host}` provenance since today both read `RecordedBy = default`). A participant the host recorded **Present** who wishes to say "I was not there" is a **dispute of the host's record** — deliberately out of scope (the gate simply *skips* for them, per the skip rule above); a separate decision if it is ever needed.
- The presence answer writes immediately (it is a domain fact, not a draft), so a participant who confirms present and then abandons the trust gate has still settled presence — the two gates commit independently.

### Step 2 — Trust `Ask` (reached only after a confirmed presence)

- «Чи змінила ця подія вашу довіру?» with two ghost buttons, «Ні, без змін» and «Так, змінила».
  - «Ні, без змін» writes **nothing** for trust — jumps to `Done`. §8a's "neutral = not answering": silence and an explicit "no change" both write zero trust signals, by design. (Presence has already been recorded in Step 1 — "no trust change" does not undo it.)
  - «Так, змінила» advances to `Answer`.

### Step 3 — Trust `Answer`

- One row per trust edge (**teacher, space/host — never student↔student**, §8a/DEC-042); a teacher or host reflecting on a participant gets a **student** row — the participant's own display name and «про цю людину», never the studio name or the host wording (#6853); each edge has an independent **Strengthened/Weakened** toggle pair. Clicking the active direction again clears it to neutral.
- Saving (`OnSave`) issues one `Client.IssueAsync` call **per edge with a non-null choice** (attendance signal + ledger append — the same single-sourced move the reflection surface already made; the closing form must **not** build a parallel trust path). An edge left neutral writes nothing for that edge.
- **The two keys — «Пізніше» and «Зберегти» — live in the shell dock only** (component-canon §4a, #6855): the page `Enter()`s them when the step opens and releases them when it ends or the page is left, and draws **no dock of its own**. «Зберегти» is lit only while at least one edge has a direction and no save is in flight; «Пізніше» returns to the feed. The mockup's `.tr-dock` stands in for the shell dock.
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

- `FeedPage.razor`'s `NavigateTo` target changes to **`/me/close/{OccurrenceId}`** (the feed item already carries `OccurrenceId`); the `/me/reflection` redirect keeps any old/bookmarked door working through the transition.
- The feed item's *appearance* (a pending-close row) still reads correctly: it is the row for an act awaiting the participant's close, whether that close is presence, trust, or both.
- Because presence is now settled **on** this surface (not assumed pre-seal), the feed item should surface for a sealed act whose participant part is **still unsettled by that participant** — not only when a trust edge is pending. That widening of the feed source's selection is a code concern for the implementation PR, noted here so the surface and its door agree.

## Decisions (Danylo, 2026-07-21)

These refine the general appearance sign-off; where they differ from it, the newer, more specific ruling wins.

- **Route → `/me/close`.** Renamed from `/me/reflection` (a reflection is only half of what the surface now does). `/me/reflection/{OccurrenceId}` **redirects** to `/me/close/{OccurrenceId}` so old links and the #3110 feed item keep working, then `/me/reflection` is retired.
- **Presence gate skipped when the host already recorded Present.** Not shown as a light "confirm" — the host is the arbiter, and a participant they marked present goes **straight to the trust `Ask`**. The gate appears only when presence is the participant's to settle (Pending, or a **timeout**-recorded `NotFulfilled`).
- **Self-attest raises only a timeout-recorded non-fulfilment.** A `NotFulfilled` the **host** recorded (a no-show mark, or an arbiter resolution) is final and cannot be raised by self-attest — the participant does not overrule the judge. `#3155` adds the `{Timeout|Host}` provenance the aggregate needs (today both read `RecordedBy = default`).

## Discrepancies / backlog

- Shares the hero/info-row visual vocabulary as `../event/[SlotId]/` under a different CSS prefix (`tr-*` vs `ev-*`) — a near-duplicate presentational pattern to fold into one shared component when the consolidation reaches this area (not a page-spec-level fix).
