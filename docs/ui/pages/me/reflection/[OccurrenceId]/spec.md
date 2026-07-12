# Trust reflection (`/me/reflection/{OccurrenceId}`) — page spec

| field | value |
|---|---|
| **Route** | `/me/reflection/{OccurrenceId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/TrustReflectionPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | page-canon §8a "Post-act trust decision" |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The post-event trust-signal surface — a faithful implementation of page-canon §8a: appears only for events that occurred, asks an unobtrusive yes/no ("did this event change your trust?"), and only on "yes" reveals a per-edge (teacher / space) Strengthened/Weakened choice. Never numeric, never a review, one-sided and private.

## Component inventory

Skeleton loading blocks (`tr-skel--hero`/`tr-skel--row`) · an event recap header + info line-rows (same visual family as `../event/[SlotId]/`'s hero/rows) · a two-step gate (`Ask` → `Answer`) · per-edge direction-only toggle pair (`tr-dk--up`/`tr-dk--dn`) · a contextual dock (`tr-dock`, Пізніше / Зберегти) shown only during the `Answer` step.

## The recap — and where each row's number comes from

Four line-rows: **time** · **teacher** · **studio** · **«Присутні»**. The first three are Scheduling's (`IEventDetailClient`, keyed by the act's `SlotId`) — it owns when the class was, who taught it, and where.

**«Присутні» is the act's own count, never Scheduling's booking count** (#2598). It is the number of participants with `Role == Student` and `Fulfilment == Present` on the `ActOccurrence` itself, carried on `OccurrenceAwaitingReflectionDto.StudentsPresent`.

- A **booking** is an intention someone declared beforehand; a **part** is what actually happened. They are different numbers and only one of them is true about the act. The page originally drew `recap.Booked` and so read **«Присутні ✓ 0»** to a student who had just been in the room — on the one screen whose entire purpose is asking a human for an honest judgement about another human. A screen that opens by telling you it was not paying attention has already answered the question it is asking.
- The **teacher is not an attendee of this row**: they are named in their own row directly above it, and the row's icon is `spots` (seats). Counting them here would name the same person twice.
- Someone expected who never arrived (`Fulfilment == NotFulfilled`) is not present and is not counted.

## Behaviour

- Loads via `ITrustReflectionClient.GetAsync`; a `null` model (already reflected, or the ~24h window closed) shows a plain "nothing to process" message with a link back to Стрічка — **not** an error state.
- **Step `Ask`**: "Чи змінила ця подія вашу довіру?" with two ghost buttons, «Ні, без змін» and «Так, змінила».
  - «Ні, без змін» (No change) writes **nothing** — jumps straight to `Done` with a "nothing recorded" message. Matches §8a's "neutral = not answering" — silence and an explicit "no change" both write zero signals, by design.
  - «Так, змінила» (Yes, it changed) advances to `Answer`.
- **Step `Answer`**: one row per trust edge (teacher, space/host — never student↔student, per §8a); each edge has an independent **Strengthened/Weakened** toggle pair. Clicking the already-active direction again clears it back to neutral (no forced choice per edge).
- Saving (`OnSave`) issues one `Client.IssueAsync` call **per edge that has a non-null choice** — an edge left at neutral writes nothing for that edge specifically (partial signal is valid: a student can strengthen the teacher relationship while saying nothing about the space).
- The privacy/never-numeric guarantee is stated inline as static copy directly on the answer step ("Приватно — тільки ви це бачите. Без чисел і зірок; отримувач не дізнається.").

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton hero + two skeleton rows, `aria-busy`. |
| not-found / window-closed | Distinct plain message + a "До стрічки" link — model is `null`, no retry offered (there's nothing to retry; the window is genuinely closed or already answered). |
| partial failure (load) | Plain error text + a "Спробувати знову" retry link — same pattern as `../event/[SlotId]/`. |
| mutation pending | `_busy` disables Save; the Save key's own label switches to an ellipsis while in flight. |
| mutation success | `Done` step shows a check icon + a message that varies by outcome ("no change recorded" vs. "thank you, N signals saved") + a "До стрічки" link. |
| mutation failure | `_notice` inline text ("Не вдалося зберегти. Спробуйте ще раз.") — page stays on the `Answer` step so the student's per-edge choices aren't lost, unlike a full-page error. |

## Discrepancies / backlog

- **No validation gate on "at least one edge answered"** beyond the Save button's own `disabled="@(_busy || !HasAnyChoice)"` — this is correct per §8's validation-failure law (per-field inline, form stays editable), just noting there's no separate error message if a student tries to save with nothing chosen; the button simply stays disabled, which is arguably the cleaner pattern and not a real gap.
- Shares the same hero/info-row visual vocabulary as `../event/[SlotId]/` (both use icon-led line-rows) but under a different CSS class prefix (`tr-*` vs `ev-*`) — a genuine near-duplicate presentational pattern worth folding into one shared component once the components consolidation reaches this area (not a page-spec-level fix).
