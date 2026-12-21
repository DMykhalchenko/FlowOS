# Practitioner rent charges (`/practitioner/rent-charges`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/rent-charges` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/RentChargesPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | `[Authorize]` (any authenticated) + `PractitionerGateLayout` |
| **Archetype** | Cross-tenant list (`/practitioner/*` family — `CollaborationsPage`, `SpacesPage`), not a Стрічка feed cell. The fold rule (page-canon §6, "a management list is a feed cell") is per-tenant operational work; a practitioner's own cross-venue obligations have no single tenant to fold into. Tenant-Desktop: variable-height record rows, container widens to 900px at desktop, stays single-column (no master-detail — page-canon §8 "Tenant-Desktop for a self-contained list/record surface", #4970). |
| **Board** | `canvas/RentCharges.html` (390) and `canvas/DeskRentCharges.html` (1440) draw the payer's rows; `canvas/RentLedger.html`, `canvas/RentCancel.html` draw the landlord's side — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | live — the page ships (`RentChargesPage.razor`, 89 lines), with `RentChargesPageTests` and the `RentChargesPageScopedCssTests` E2E scenario covering it. Read «spec-first, not yet implemented (#4642 …)» here until **#4969**, which is what that row said for as long as the page had existed: the spec was written ahead of the code, as intended, and then nothing moved the row when the code landed. |

## Purpose

The practitioner's own list of rent charges owed **across every venue they lease from** — DEC-096's other half of "recorded and visible to the two parties" (the landlord's half lives in the «Оплати» feed cell, `RentChargeDetail`). **Read-only**: DEC-096 gives the practitioner no transition — only the landlord settles or waives (`RentCharge.Settle`/`Waive` read the caller's own tenant scope as the enforcement, and this route has none to offer). This page exists so a teacher can see what they owe without asking each studio individually, not so they can act on it.

**Title — «Розрахунки» (#4969).** It read «Що ви винні» / "What you owe" until then. The old label was accusatory and answered neither "owed to whom" nor "for what", on a surface a practitioner sees routinely; the neutral term also survives the page becoming two-sided if it ever does. The string (`RentCharges.Title`) is reused as the header link on `/practitioner/collaborations`, so it names this page in two places and the rename moved both — see that page spec's #4642 bullet. The amount-in-a-badge idea raised alongside the rename was deliberately NOT taken: this page is read-only per DEC-096, and a total is a separate claim needing its own query.

## Entry point

Linked from `/practitioner/collaborations`'s header, next to the conditional «Запросити» — always visible (`docs/ui/pages/practitioner/collaborations/spec.md`, #4642). Cross-referenced from `HostLease`'s own practitioner surface, [`/practitioner/host-leases`](../host-leases/spec.md) (#4646, which added its link to the same header) — the two are siblings: a lease is the agreement, a rent charge is what the agreement has billed so far.

## Component inventory

Follows `CollaborationsPage`'s hand-rolled shape exactly (`.cl-*` classes, reused rather than a parallel set — this page adds only what `CollaborationsPage.razor.css` does not already define): `.cl-card` per charge, a status pill (colour+text, no background), no action buttons at all — the read-only case `CollaborationsPage`'s `Ended` status branch already establishes (a status pill and nothing else). Each card's amount renders through `AdminMoneyDisplay.Format()` (e.g. «600,00 ₴») — a rent charge has no public twin, same operator-surface shape `DebtDetail`/`RentChargeDetail` use. **Not** `Money.ToDisplay()` (#5803).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["RentCharges.Loading"]`, `aria-busy="true"` — no skeleton, matching `CollaborationsPage`. |
| empty | Title + hint text, **no CTA** — a practitioner cannot self-create a rent charge; it exists only once a landlord's lease bills them (same "no CTA" reasoning `CollaborationsPage`'s empty state gives for collaborations). |
| populated | Flat list, every status (Due/Settled/Waived/Cancelled) in one list — no filter/tab, matching `CollaborationsPage`'s "no filter/tab by status" rule: a practitioner's full rent history across every venue is one list, not four. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + `[Authorize]`. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")`, matching `CollaborationsPage`. |

## Behaviour

- Loads all of the actor's rent charges via `IRentChargeClient.GetForPractitionerAsync(actorId)` — cross-tenant by construction (`IRentChargeRepository.ListForPayerAsync`, keyed on the `RentPayer` subject VO, not a tenant).
- Landlord name is rendered as the **real studio name** (`LandlordName`, batch-resolved once per distinct tenant in `RentChargeClient.GetForPractitionerAsync`, mirroring `CollaborationClient.GetOwnCollaborationsAsync`'s `TenantName` resolution, #1911) — falls back to a localized "unknown studio" label only if resolution returns empty.
- Sorted newest-first (`RecordedAt` descending) — no window: a practitioner's total rent history across every venue is not expected to be unbounded the way a studio's client roster is (page-canon §6's "thousands of clients" span concern does not apply to one person's own obligations).
- Status pill text: Due → «Очікує», Settled → «Оплачено», Waived → «Списано», Cancelled → «Скасовано» — the same four words `RentChargeDetail`'s outcome line uses, so the two surfaces read as one vocabulary.

## What this page deliberately does not offer

- **No settle/waive/dispute action.** DEC-096: only the landlord may settle or waive, and there is no "I paid" claim this page could record that FlowOS would treat as anything but a hint (DEC-096: "if a teacher-side claim is ever wanted it is a hint on the row, never a transition" — not built here, not asked for by #4642's acceptance criteria).
- **No per-venue grouping/tabs.** A flat list, matching `CollaborationsPage`'s own "no filter/tab by status" rule — a practitioner renting from three venues is not helped by three separate screens for a total that is small by construction (rent charges accrue per occurrence, not per booking).

## Open

- **A landlord tenant with no resolvable name** (deleted/suspended studio) falls back to a generic label (`RentCharges.LandlordFallback`) rather than a raw GUID — the same rule `CollaborationsPage`'s `Collaborations.StudioLabelUnknown` already states for the symmetric case.

## The head stays, the rows scroll (#9462, page-canon §2)

A list page on the shared mechanism: the title stays under the app header and the charges are the one scroller (`flow-list-scroll`). The column keeps the position it had (title at 32 / 90 on a phone, 110 from 768).

## The payer's row (#9638)

A row is the shared list row of the lease rows (`FeedStudiosLeases`): a 34 px initial disc, the studio's name in sans over «date · amount», and where the charge stands as the word on the right (Очікує / Оплачено / Списано / Скасовано). **No action pill on a due row** — the payer has no transition (DEC-096; only the landlord's «Отримано» on `RentLedger` settles), so «Сплатити» / «Нагадати» are not drawn. Rows are grouped by month, newest first (board RentCharges, DeskRentCharges): the section line carries the month and what is still due, else what was paid, and no sum for a month of only waived or cancelled charges. A head of an eyebrow, the title and one sentence sits above the list. At 1440 a single column from the plate's right edge + 36 (D52-K4a), no right panel; the 900 px cap is gone. The head sits 22 px from the top of the frame with a 32 px title (board DeskRentCharges); the phone keeps 28 px (#8393).
