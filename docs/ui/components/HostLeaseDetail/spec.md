# HostLeaseDetail — spec

| field | value |
|---|---|
| **Type** | `HostLeaseDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/HostLeaseDetail.razor` (new — #4646) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · **HostLeaseDetail** |
| **Vocabulary** | FeedItem (expanded) — **host-lease** kind, `HostLeaseFeedItem` (landlord) / `LeasedHallFeedItem` (grantee) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | shipped (#4646; grantee side added #5953) |

The **expanded view of one host lease** — the drill-in of a row in the landlord's «Оренда» cell (`pages/me/feed`, host facet) **and, since #5953, of a row in the grantee's «Оренда залів» cell** (teacher facet). One sheet, two sides: §6b's family law gives a detail per item **kind**, and a lease is one kind — what differs is which party is reading it and therefore which of the aggregate's own transitions are reachable (`Side`, below). Not money: a lease is a **permission** over a hall and a window, at a rate the rent charges it later raises will copy. Its sibling `RentChargeDetail` is the money half; the link between them is one-directional and stated in both specs.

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
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions morph the nav-dock via `ShellDockState`, like every §6b sibling — no per-detail button row.

## Content

- **Hero, by side** — `Landlord`: the **grantee's** display name as the focus. `Grantee`: the **studio's** name, because that is the half of the DTO `GetForGranteeAsync` populates and the only one that tells the reader whose venue they are being offered (the other side's name is their own). Either way the focus is the counterparty, never the reader.
  The rest of the hero is identical on both sides: the localized scope line («вся студія» or the hall's name) as the ctx eyebrow, the window as the sub-line. A name is resolved by the client (`GetPractitionerDisplayNameHandler` for a grantee, `ITenantRepository` for a studio), never a GUID; an unresolvable counterparty falls back to the same generic label `RentChargeStateFormatter.PayerFallback` establishes for the symmetric case.
- **Rate line** — an icon line-row: `Money.ToDisplay()`, or the localized «безкоштовно» at zero. DEC-098 makes a free lease a real term, not a missing value, and a currency-formatted `0.00 UAH` reads as the latter.
- **End-reason field** — appears only once «Завершити» is chosen (see Dock); a single-line text input, the same law `RentChargeDetail`'s waive-reason and `CollaborationsPage`'s End-reason already follow: an input that is the record's own argument lives in the body, never in a second sheet (§6b — a detail sheet must not open another sheet).
- **Terminal outcome line** — when the lease is `Declined`/`Withdrawn`/`Ended`: the outcome word, plus for `Ended` the recorded reason code (localized where a mapping exists, the raw code otherwise — `DomainErrorLocalizer`'s own fallback rule).
- **Error** — a localized domain error under the body (`flow-inline-message-error`) when a transition is refused; the dock re-enables.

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
| **Active** | «Назад» only — ending a live grant is the landlord's act (`EndHostLeaseCommand` is scoped by tenant alone and carries no actor), and a key the domain will not honour for this reader is offered-then-refused |
| a transition is in flight | the acting key shows "…" and disables; the other stays as-is |
| **terminal** | «Назад» only |

Both answers take no argument beyond the actor — `Accept(now)`/`Decline(now)`, each behind `RequireProposed()` — so each is one tap, the «Відкликати» shape rather than the «Завершити» one.

### Why «Відкликати» needs no argument and «Завершити» does

Asked of the aggregate, not assumed. `HostLease.Withdraw(now)` takes only the clock and refuses anything but `Proposed`; `HostLease.End(reasonCode, now)` **refuses a blank reason** (`host_lease.reason_code_required`) and accepts `Proposed` or `Active`. Offering «Завершити» before its argument exists would be offered-then-refused — §6b's named failure, and the exact shape `RentChargeDetail`'s waive key already avoids.

**«Відкликати» is not offered on an `Active` lease** even though ending one reaches the same terminal place: `RequireProposed()` would refuse it, and the two are different acts to the other party — retracting an offer nobody answered, versus ending a grant somebody accepted and may already have built a schedule on.

## What this sheet deliberately does not offer

- **No «Прийняти»/«Відхилити» on the LANDLORD side.** DEC-032/DEC-098: only the grantee answers, and `AcceptHostLeaseHandler` checks the acting actor against `GranteeActorId`. The studio's own tenant scope cannot express the other party's consent — that is the whole reason the check exists rather than being a comment. Those keys live on the grantee's side of this same sheet (#5953), reached from «Оренда залів»; they were on `/practitioner/host-leases` until that page folded into the cell.
- **No rate, hall or window edit.** `HostLease` exposes no mutator for any of the three (DEC-098): re-terming means ending this lease and proposing another, so a charge already raised can never be retroactively repriced.
- **No «this ended, so revoke what it created».** `End` stops authorising the *next* create and touches nothing already created — a `SlotOwner` is fixed at slot creation the way `Order.Payee` is fixed at booking confirmation (#4544). The sheet says so in a fixed sub-line under the reason field rather than letting a landlord infer that ending a lease unwinds a month of scheduled classes.

## Open

- **An expired-but-`Active` lease** (window passed, never ended) renders the same terminal-looking «завершилась» read the practitioner page computes, and keeps «Завершити» — the domain still permits ending it, and doing so is what records *why*. Stated here so the live key on a visibly-past row does not read as a bug.
