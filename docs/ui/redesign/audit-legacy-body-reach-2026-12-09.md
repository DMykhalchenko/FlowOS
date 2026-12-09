# What the old class-sheet body still draws — measured by role × state (2026-12-09)

Trace ID: TRC-UI-REDESIGN-LEGACY-REACH-001

Layer 7 of #10828 (D52-E14). Layer 0 (`audit-legacy-inventory-2026-11-18.md`) named the old body of `EventDetail` (`.ev-hero`) as the fallback `else`; since then the owner, follower, queue, not-booked and booked views were built. This file says what the fallback still serves **today**, with no step open, and which of those states have a ratified board. It is measured, not read from code: `EventDetailPageTests.TheClassSheet_DrawsTheBodyOfItsRole_AndOnlyTheListedStatesStillDrawTheOldOne` renders the real `EventDetail` per row and reads which root it drew. The same file holds the list, and it only shrinks.

Limits of the measure: no step open (steps are `audit-eventdetail-steps-2026-11-18.md`); one viewer per row; a host whose roster read returns nothing is drawn the owner view (`_rosterFailed`, #12188), so no host row is legacy; the component is rendered with test doubles, so a row is the view choice, not the data behind it.

## Matrix (the test rows)

| Viewer | Class state | Draws | Board |
|---|---|---|---|
| not booked | open, ahead | `EventStudentView` | `EventStudent`, `Detail` |
| not booked | **individual** | **old body** | none |
| not booked | **started / finished** | **old body** | none |
| not booked | **cancelled** | **old body** | none |
| not booked | **draft** | **old body** | none (a student should not reach it) |
| not booked | **no studio** | **old body** | none (`EventOwnerSolo*` are the owner's) |
| guest | open, ahead | `EventStudentView` | `EventStudent` |
| guest | **started / finished** | **old body** | none |
| guest | **no studio** | **old body** | none |
| booked | ahead (studio, individual, no studio) | booked head | `EventStudentBooked`, `EventStudentUnpaid`, `BookedSheet*` |
| booked | **started / finished** | **old body** | none |
| queued | ahead | `EventQueueView` | `EventQueue` |
| queued | **started** | **old body** | none |
| host | every state (ahead, started, cancelled, draft, individual) | `EventOwnerView` | `EventOwner*` |

Nine rows still draw the old body. Every one is a state no board draws for a viewer who is not the host; the code cannot be written until each has a board, and the old body cannot be deleted before.

## Questions for the owner (each with a recommendation)

1. **Not booked, class cancelled** (a link, a notification, a feed row of yesterday). Recommend: `EventStudent` with the eyebrow «Скасовано», the same head, no key but «Назад»; «Інші дати» when the series has them (`DetailSeries` already draws that row).
2. **Not booked, class started or finished** (and a guest). Recommend: `EventStudent` read-only — eyebrow «Заняття вже відбулося» / «Триває», no «Записатися», no «Стати в чергу»; the place and the teacher stay.
3. **Booked, class started or finished.** Recommend: the booked head of `EventStudentBooked` without «Скасувати» and «Перенести», eyebrow «Було», and the one line that says whether she was marked present. Today she gets the old hero with the attendee names.
4. **In the queue, class started.** The place is gone. Recommend: the same sheet as question 2, one line «Ви були в черзі».
5. **Not booked, an individual class** (one seat, 1:1). Recommend: `EventStudent` with «Індивідуальне · одне місце», no «Хто ще», a full class says «Місце зайняте» without the queue key.
6. **Not booked or guest, a class with no studio** (a teacher's own class). Recommend: `EventStudent` without the space chip and without «Веде» (the teacher is the head), the price as the teacher's.
7. **Draft for a viewer who is not the host.** Recommend: not a view at all — the route answers like an unknown class («Заняття не знайдено»). No board is drawn; whether the route already answers so is not measured here.

Questions 2 and 3 cover the most traffic (everyone who opens a class after it ended); 1 and 6 are next. Until the answers, the rows stay in the test as legacy and nothing in `src/Web` changes.

## What this does not claim

Steps (the pay step, the cancel reason, the move) are not in this matrix; the steps audit stands. The live walk of layer 7 on staging is not done by this file. Learning plans stay on HOLD.
