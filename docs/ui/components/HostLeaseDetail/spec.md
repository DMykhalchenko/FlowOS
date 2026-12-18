# HostLeaseDetail — spec

| field | value |
|---|---|
| **Type** | `HostLeaseDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/HostLeaseDetail.razor` (new — #4646) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · **HostLeaseDetail** |
| **Vocabulary** | FeedItem (expanded) — **host-lease** kind, `HostLeaseFeedItem` (landlord) / `LeasedHallFeedItem` (grantee) |
| **Board** | `canvas/RentRequest.html`, `canvas/RentLedger.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | shipped (#4646; grantee side added #5953); the record rows, the rate's unit and the «use» block added #6315; the counterparty link and the classes list added #6328 |

The **expanded view of one host lease** — the drill-in of a row in the landlord's «Оренда» cell (`pages/me/feed`, host facet) **and, since #5953, of a row in the grantee's «Оренда приміщень» cell** (teacher facet). One sheet, two sides: §6b's family law gives a detail per item **kind**, and a lease is one kind — what differs is which party is reading it and therefore which of the aggregate's own transitions are reachable (`Side`, below). Not money: a lease is a **permission** over a hall and a window, at a rate the rent charges it later raises will copy. Its sibling `RentChargeDetail` is the money half; the link between them is one-directional and stated in both specs.

FOCUS = **who may create here, and until when** — the grantee's name is the focus, the window the sub-line. Unlike its money siblings, whose focus is an amount: the decision this sheet supports is «чи діє цей дозвіл», and the rate is a term of it, not its subject.

## Why this is not `RentChargeDetail` (and not a status row on the practitioner)

Different aggregate (`Leasing.HostLease`, not `RentCharge`), different subject (a permission, not an obligation), different next-move (withdraw/end vs settle/waive). §6b's family law is exactly this test: a group whose rows carry a *different kind* of next-move gets its own detail. Folding leases into «Оплати» would also make every count of "money" silently include rows that are not money.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Lease` | `HostLeaseFeedItem` | — | **EditorRequired.** The full feed row (id, grantee, hall, window, rate, status); no fetch. |
| `StudioTenantId` | `Guid` | — | **EditorRequired.** The granting studio — the tenant every transition is scoped by. On the grantee side it comes from the row itself (`HostLeaseDto.StudioTenantId`), never from a tenant claim: the reader may have no tenant, and the lease's own tenant is the studio's. |
| `Side` | `HostLeaseSide` | `Landlord` | Which party is reading. `Landlord` → «Відкликати»/«Завершити», hero names the grantee. `Grantee` → «Прийняти»/«Відхилити», hero names the studio. It selects among the aggregate's existing guards; it does not restate them. |
| `GranteeActorId` | `Guid?` | `null` | **Required when `Side="Grantee"`.** The acting actor, passed to `Accept`/`Decline` — the handlers refuse a lease offered to anyone else (`host_lease.not_the_grantee`), which is the enforcement, not a formality (DEC-032/DEC-098). |
| `OnResolved` | `EventCallback<HostLeaseDto>` | no-op | Raised after **any** successful transition — withdraw or end on the landlord side, accept or decline on the grantee's — carrying the state the sheet **read back** — never one the caller infers. The cell replaces the row in place (a terminal lease stays in «Оренда», unlike a settled debt leaving the money list) and clears its selection. |
| `OnOpenClass` | `EventCallback<Guid>` | no-op | Raised with a slot id when a row of the classes list (below) is tapped. The host **replaces** the sheet with that class's `EventDetail` — the #6314 `BookingDetail` hand-off (`FeedPage.OpenClassFromDetail`), never a sheet stacked on this one (§6b). «Назад» from the class returns to the list, not to the lease: the family has no back-stack. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions morph the nav-dock via `ShellDockState`, like every §6b sibling — no per-detail button row.

## Content

- **Hero, by side** — `Landlord`: the **grantee's** display name as the focus. `Grantee`: the **studio's** name, because that is the half of the DTO `GetForGranteeAsync` populates and the only one that tells the reader whose venue they are being offered (the other side's name is their own). Either way the focus is the counterparty, never the reader.
  The rest of the hero is identical on both sides: the localized scope line («вся студія» or the hall's name) as the ctx eyebrow, the window as the sub-line. A name is resolved by the client (`GetPractitionerDisplayNameHandler` for a grantee, `ITenantRepository` for a studio), never a GUID; an unresolvable counterparty falls back to the same generic label `RentChargeStateFormatter.PayerFallback` establishes for the symmetric case.
- **Counterparty link (#6328)** — the focus name is a link to the counterparty's public page: `/p/{slug}` for the grantee (landlord side), `/s/{slug}` for the studio (grantee side) — `EventDetail`'s hero-title-link shape (#4801). The slug travels on `HostLeaseDto` (`GranteeProfileSlug` / `StudioSlug`, each populated by the side that resolves that party's name) and is gated exactly as the destination gates it: an **Active** practitioner profile, an **Active** tenant with a slug. Anything else renders the name as plain text — a link to a page that refuses the reader is a dead link (#1897).
- **Hall — text, not a link (#6328, owner ruling).** The eyebrow stays unlinked: FlowOS has no hall surface to open (`SpaceDetail` is an unclaimed *slot*, not a hall, and `/s/{slug}/classes` reads no hall parameter). Inventing one belongs to its own issue, not to this sheet.
- **Rate line** — a line-row: `AdminMoneyDisplay.Format()` **with its unit, «за заняття»**, or the localized «безкоштовно» at zero. DEC-098 makes a free lease a real term, not a missing value, and a currency-formatted `0.00 UAH` reads as the latter. The unit is not a choice the lease carries — the domain has exactly one: `RentChargeOnScheduleCreatedHandler` raises **one charge per class created under the grant** (#4647, DEC-094 rule 5), at the lease's rate. So «за заняття» is a fact of the model, and «Ціна 100,00 ₴» alone left the reader to guess between per hour, per class and flat (#6315).
- **Record rows (#6315)** — the lease's own history, one line-row per instant the aggregate recorded, each **omitted when it did not happen**, each rendered on the **studio's clock** (`StudioTime.ToDisplay`, never `.LocalDateTime`, which is UTC on every deployed container — #4771):
  - **Запропоновано** — `ProposedAt`, always.
  - **Прийнято** — `AcceptedAt`, once the grantee accepted.
  - **Відхилено / Відкликано / Завершено** — `TerminatedAt`, for the three terminal statuses; for `Ended` the recorded **reason** is the row's sub-line — its sentence when it is a known code (`DomainErrorLocalizer.TryLocalize`), **the text as written** otherwise, which is the usual case: the reason is what the landlord typed into the field below. **Not `Localize()`**, whose fallback for an unknown string is «Error: <text>» — until #6315 every ended lease's reason rendered with that prefix.
  - **Строк минув** — for an `Active` lease whose window has passed: the window's **last day**, the same day the hero's window ends on. Expiry is a computed read (DEC-098), so no stored instant exists; before #6315 this row paired the expired label with `AcceptedAt` («Строк минув · 07.09.2026» under a window running to 14.09), which read as a contradiction of the hero.
  - **Who** acted is not a separate field because the model leaves no choice: only the studio proposes, withdraws and ends; only the grantee accepts and declines (`HostLease`, DEC-032/DEC-098). The row's label is the act, and the act names its party.
- **Use block (#6315)** — «Використання»: what the grant has actually been used for, read from the rent charges raised under it (`IRentChargeClient.GetUseForLeaseAsync`, one tenant-scoped read by lease id, loaded when the sheet opens):
  - **Занять за дозволом** — charges not `Cancelled` (a cancelled occurrence never happened, DEC-096);
  - **Нараховано** — their sum; **Сплачено** / **Очікує оплати** / **Прощено** — the `Settled` / `Due` / `Waived` shares, each omitted at zero.
  - Shown only for a lease that was ever **accepted** (`AcceptedAt` set) and has a **non-zero rate**. A proposed/declined/withdrawn lease authorised nothing, and a free lease raises no charges by design (DEC-096 — *the absence of a charge IS the record of a free grant*), so the block would be a row of zeros that reads as "unused" when the truth is "not measured this way". An accepted lease with no charges yet reads «Занять ще не було».
  - Loads after the rest of the sheet, with no skeleton (the rows above it do not move — it is the last block). A failed load shows one muted line, «Не вдалося завантажити використання», and never blocks the dock: it is context for the decision, not its input.
- **Classes block (#6328)** — «Заняття за дозволом»: the classes the grantee created under the grant, one tappable row each, raising `OnOpenClass` (see API). Read by `IHostLeaseClient.GetClassesAsync` when the sheet opens, the same load discipline as the use block (after the rows, no skeleton, a failed load is one muted line «Не вдалося завантажити заняття» and never blocks the dock).
  - **Which classes.** A slot records no lease id, and the grant that authorised a class is resolved at the class's **creation instant** (`RentChargeOnScheduleCreatedHandler`), which a slot does not store. So:
    - **Paid lease** — the classes its **rent charges** were raised for, excluding cancelled ones. The charge already recorded which grant authorised the class, so this is exact: a class created under the lease but starting after it ends is listed, a class inside an overlapping renewal appears only on the lease that charged it, and the row count always equals the use block's «Занять за дозволом».
    - **Free lease** — no charges exist (DEC-096), so the slot's own fields are all there is (owner ruling): owned by the grantee (`SlotOwner.Practitioner`), in the granting studio's tenant, in the leased hall (any hall for a whole-studio lease), **starting inside the window** (`[EffectiveFrom, EffectiveTo)`, the same exclusive end as `AuthorisesAt`), not cancelled. This approximates the creation-instant rule: a class created in the window but starting after it is missed, and two overlapping free leases for one grantee and hall both list a class. The model gives no finer key.
  - **Shown for every accepted lease, free ones included** — exactly where the use block is absent: a free lease raises no charges (DEC-096), so this list is the *only* record of what it was used for. Not shown before acceptance (a proposed/declined/withdrawn lease authorised nothing).
  - **Row** — `PractitionerDetail`'s class-row grammar (#6316): `schedule` icon · title with the date as its sub-line · start time · `chevron-right`, all on the studio clock. The row's **one** target is the class.
  - **Its rent charge, inline (owner ruling).** On a paid lease, a class's charge rides the row as a muted sub-value — amount and state («сплачено» / «очікує оплати» / «прощено») — and is **not** a second tap target. Settle and waive stay in the landlord's «Оплати» cell (`RentChargeDetail`); a second route to the same settle would be two places to change one record. The grantee has no rent-charge sheet at all (`/practitioner/rent-charges` has no drill-in), so inline is the only honest shape on both sides. The charge is matched to its class **server-side**, in the Web composition root that minted the occurrence ref (`OccurrenceRef.ForSlot` and its inverse `TryGetSlotId`, side by side so they cannot drift). Leasing still never parses the ref, and neither does the markup (`RentChargeDetail` spec).
  - **Order and cap** — by start time, ascending (a lease reads as a ledger); the first 5 render, a «ще N» control reveals the rest — the cap-plus-expand shape of `PractitionerDetail` (#6316), sized for a grant that can carry a daily class for months.
  - **None yet** — on a free lease, «Занять ще не було» under the heading. On a paid lease the use block already says it, so the classes block renders nothing rather than the same sentence twice.
- **End-reason field** — appears only once «Завершити» is chosen (see Dock); a single-line text input, the same law `RentChargeDetail`'s waive-reason and `CollaborationsPage`'s End-reason already follow: an input that is the record's own argument lives in the body, never in a second sheet (§6b — a detail sheet must not open another sheet).
- **Terminal outcome** — carried by the record rows above (the terminal row, with the end reason as its sub-line). It was a separate paragraph under the rows until #6315, which put the same fact on the sheet twice once the record rows existed.
- **Error** — a localized domain error under the body (`flow-inline-message-error`) when a transition is refused; the dock re-enables.

## Sheet grammar (#6726)

Boards `HostLeaseDetail`, `HostLeaseDetailProposed`, `HostLeaseDetailOffer`, `HostLeaseDetailEnd` and their `Desk*` pair (D52-D1, owner 2026-11-19; #10957): the money family's sheet (`DebtDetail`).

- **The hero** is the hall (or «вся студія») as the eyebrow, then a 40 px initials circle with the counterparty's name (a link when they have a public page) and the **sub-line «window · state»**: «15 жовт. — 15 січ. · діє» (the year only when it is not the current one). The state is the last word of the sub-line — «діє» · «чекає відповіді» (the landlord's proposed lease) · «пропонують вам» (the teacher's offer) · «строк минув» · «відхилено» · «відкликано» · «завершено» — **there is no badge** (the one-badge grammar of #6721 is retired for this sheet). Expiry is a read (DEC-098).
- **The record rows are labelled facts** — Ставка («300 ₴ за заняття» or «безкоштовно») · Запропоновано · Прийнято, plus the dated terminal row («Завершено» with its reason as the row's sub-line, or «Строк минув» with the window's last day). A date is «2 жовтня», and a moment of today «сьогодні, 10:14». «Використання» (only an accepted paid lease): «Занять за дозволом», «Нараховано» and the shares; then the first five classes, a row opens the class.
- **A proposed lease** says one line under the rows: until it is accepted the permission opens nothing (the landlord's side, without the name — it is in the hero and names are not declined, owner 2026-11-19); **the teacher's offer** says what accepting allows («в цьому залі» or «в будь-якому залі цього простору») and what it costs («За кожне заняття простір нарахує …», or «Це безкоштовно.»). **The end step** asks «Причина» and says the classes already placed stay and that the grantee cannot place new ones.
- **The classes list keeps its icon rows** — each opens a class, so it is a control, not a fact (grammar rule 3).
- The end-reason field is a form line and is unchanged.

## Dock

| State | The dock offers |
|---|---|
| **Proposed** (unanswered) | «Назад» + **«Відкликати»** (primary — `Withdraw` takes no argument, so one tap is the whole act) |
| **Active**, no end prompt open | «Назад» + **«Завершити»** (primary, opens the reason field) |
| end-reason prompt open | «Назад» + «Скасувати» (closes the prompt) + **«Завершити»** (primary, **disabled** until the reason is non-blank) |
| a transition is in flight | the acting key shows "…" and disables; the others stay as-is |
| **terminal** (Declined/Withdrawn/Ended) | «Назад» only |

On the **grantee** side (`Side="Grantee"`, #5953) the same table reads:

| State | The dock offers |
|---|---|
| **Proposed** (unanswered) | «Назад» + **«Прийняти»** (primary) + **«Відхилити»** |
| **Active**, not a rental of the reader, or its window has begun | «Назад» only — ending a live grant is the landlord's act (`EndHostLeaseCommand` is scoped by tenant alone and carries no actor), and a key the domain will not honour for this reader is offered-then-refused |
| **Active**, the reader's own confirmed rental not yet begun (#13161, D18-T6, board `HostLeaseDetailRental`) | **«Скасувати оренду»** (destructive) — turns the sheet into the step of `RentCancel` / `RentCancelNoLink`; `ITeacherRentalCancelClient.GetForLeaseAsync` decides, and a failed read leaves the key absent |
| a transition is in flight | the acting key shows "…" and disables; the other stays as-is |
| **terminal** | «Назад» only |

Both answers take no argument beyond the actor — `Accept(now)`/`Decline(now)`, each behind `RequireProposed()` — so each is one tap, the «Відкликати» shape rather than the «Завершити» one.

### Why «Відкликати» needs no argument and «Завершити» does

Asked of the aggregate, not assumed. `HostLease.Withdraw(now)` takes only the clock and refuses anything but `Proposed`; `HostLease.End(reasonCode, now)` **refuses a blank reason** (`host_lease.reason_code_required`) and accepts `Proposed` or `Active`. Offering «Завершити» before its argument exists would be offered-then-refused — §6b's named failure, and the exact shape `RentChargeDetail`'s waive key already avoids.

**«Відкликати» is not offered on an `Active` lease** even though ending one reaches the same terminal place: `RequireProposed()` would refuse it, and the two are different acts to the other party — retracting an offer nobody answered, versus ending a grant somebody accepted and may already have built a schedule on.

## What this sheet deliberately does not offer

- **No «Прийняти»/«Відхилити» on the LANDLORD side.** DEC-032/DEC-098: only the grantee answers, and `AcceptHostLeaseHandler` checks the acting actor against `GranteeActorId`. The studio's own tenant scope cannot express the other party's consent — that is the whole reason the check exists rather than being a comment. Those keys live on the grantee's side of this same sheet (#5953), reached from «Оренда приміщень»; they were on `/practitioner/host-leases` until that page folded into the cell.
- **No rate, hall or window edit.** `HostLease` exposes no mutator for any of the three (DEC-098): re-terming means ending this lease and proposing another, so a charge already raised can never be retroactively repriced.
- **No «this ended, so revoke what it created».** `End` stops authorising the *next* create and touches nothing already created — a `SlotOwner` is fixed at slot creation the way `Order.Payee` is fixed at booking confirmation (#4544). The sheet says so in a fixed sub-line under the reason field rather than letting a landlord infer that ending a lease unwinds a month of scheduled classes.

## Open

- **An expired-but-`Active` lease** (window passed, never ended) reads «Строк минув» with the window's last day, and **keeps «Завершити»** — the domain still permits ending it, and doing so is what records *why*. Re-confirmed on #6315, where the owner's screenshot raised it as a possible defect: hiding the key once `!AuthorisesAt(now)` would leave every expired grant with no reason on record, and the key is a close-out, not a revocation. Stated here so the live key on a visibly-past row does not read as a bug.
- **Links out (#6315 scope note → #6328).** The counterparty and the classes are linked (above). Two targets stay unlinked on purpose: the **hall**, because no hall surface exists, and the **individual rent charge**, because its settle/waive belongs to «Оплати» and the grantee has no charge sheet — each would need a surface of its own first.
- **The hero's window was rendered on the server's clock** — `HostLeaseStateFormatter.Window` used `.LocalDateTime`, UTC on the deployed containers, so a window starting at Kyiv midnight read one day early. The sheet now renders it on `StudioTime` (#6315); the feed rows that share the formatter are the follow-up issue linked from #6315.
