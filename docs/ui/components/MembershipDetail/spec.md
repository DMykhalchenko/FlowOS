# MembershipDetail — spec

| field | value |
|---|---|
| **Type** | `MembershipDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/MembershipDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Board** | `canvas/Memberships.html`, `canvas/MembershipSheet.html`, `canvas/MembershipSheetSuspended.html`, `canvas/DeskMembershipSheet.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## What is specific to this sheet

**«Дійсний до» is a DATE, rendered as stored (#3066).** The membership is usable through the whole of that
day. It is not converted through a timezone the way a class time is (#3058) — a class is a moment and must
be converted; a membership boundary is a calendar label that was never in any zone, so a conversion can
only move it. The `ToLocalTime()` this replaced was a no-op on the UTC server and one day EARLIER anywhere
west of it — invisible exactly where anyone was looking.

## Sheet header — the boards, not the DetailSheet grammar (#10099)

**Ruling (owner, 2026-11-12): for this sheet the boards `MembershipSheet` / `MembershipSheetSuspended` / `DeskMembershipSheet*` win over the [DetailSheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) of #6726.** The other members of the family keep the grammar; this one is an exception recorded here and nowhere else.

- **Title** — the plan name (26px display). **The line under it** — «Ірина Мороз · Простір Дихання» (15px, `--sumi-2`): the client, then the space, whose name is read once per circuit through `ShellSpaceNameState`; until it is read, or if it cannot be, the client stands alone. There is no uppercase eyebrow.
- **The state is a dot and a word** (10px dot, 14px/600): «Активний» in `--take-ink`, «Призупинено» in `--rose-ink`, «Термін дії минув» in `--sumi` — the last one is read from the term (`TenantMembershipView.HasLapsed`), never from a stored status: nothing stores Expired (DEC-382, #8655), so a lapsed membership is Active in the store and is shown with this word, without the visits fact and without Suspend. A status with no resource draws nothing (never the enum name). It is no longer a pill on the right.
- **A spent membership** (Active with no visits left) is still Active and in date, so it keeps the one pill, «Візитів не лишилось» (**wait**, the DetailSheet badge row): nothing in «Активний» reveals it can no longer be used. It is the only badge this sheet draws.
- **Facts** are labelled rows in sentence case (12px label in a 96px column, 15px value on its left edge): «Чинний до» — a date, rendered not converted (#3066), long month: «30 листопада 2026» — and «Пауза» — «Використано N з M днів · ще K», the plan's allowance used and left, the last fact row in every state (board `MembershipSheetPause`; no row when the plan has no pause rule or sells none — allowance 0); a membership whose plan has no pause rule has no such row (DEC-418, #10847; boards `MembershipSheet`, `MembershipSheetSuspended`, `DeskMembershipSheet`, `DeskMembershipSheetSuspended`) — and «Залишилось візитів» (only while Active), «2 з 8» when the read carries the visits already taken (`ConsumedVisits`), otherwise the bare count.
- **Why the feed's `ContextLine` stays gone.** It carried «Ім'я · 3 візити лишилось», which mixed a state into the hero (#6726). The line under the title is derived from `Membership` and the space's name, not passed in.
- **The row swipe (board `SwipePlans`, DEC-329 S3, #10079; phone and touch only, via `FlowSwipeRow`):** an active membership in the timeline swipes to «Продовжити» (positive, first — the same sheet as the «Продовжити» of «Закінчуються») and «Пауза» (the service key); a suspended one to «Відновити»; one whose term is over to «Продовжити» only. Pause and resume run at once and a toast («Абонемент призупинено · Скасувати») gives the step back. The rows of «Закінчуються» carry a visible «Продовжити», so they have no swipe (D15-W1).
- **No reason field** (boards `MembershipSheet` / `MembershipSheetSuspended`, #8676 / #10079): «Призупинити» (rose, the pause glyph) acts at once — the action is reversible — and the event carries the code `studio.manual`; a suspended membership shows «Відновити» (the play glyph, main key) instead, calling the resume of #9797. «Редагувати» stands first in both.

- **Unlimited memberships (#6736).** A membership with no visit cap stores `RemainingVisits = 0` by construction, so «0» is not «none left». `TenantMembershipView.IsUnlimited` (from `MembershipDto`) carries the distinction: the fact reads **Візити — Безліміт**, the «Візитів не лишилось» badge is never drawn, and the feed row reads «Безліміт» instead of «Візитів не лишилось».

## People of a shared membership (DEC-451, #13667)

Boards `MembershipSheetShared` / `DeskMembershipSheetShared` and `MembershipMemberRemove`; behind `Release.Memberships.Shared`, and only for a membership with more than one seat.

- «Учасники · N з M» with «списано» on the right, between the facts and the class groups. The owner is first and has no chevron.
- «Додати учня» while a seat is free; it opens the shared client picker.
- A member row asks «Прибрати учасника?»; only «Прибрати» removes, and the one dock key goes back to the sheet.
- A planned or used class carries the member's first name.
