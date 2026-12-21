# Practitioner host leases (`/practitioner/host-leases`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/host-leases` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/HostLeasesPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | `[Authorize]` (any authenticated) + `PractitionerGateLayout` |
| **Archetype** | **Retired — this route is a redirect** (#5953). It was a cross-tenant list in the `/practitioner/*` family; the list is now the **«Оренда приміщень» feed cell** (`docs/ui/pages/me/feed/spec.md`). |
| **Board** | `canvas/RentRequest.html`, `canvas/RentLedger.html`, `canvas/HallDay.html`, `canvas/Halls.html`, `canvas/ActualRent.html`, `canvas/RentLedgerDark.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | folded into a feed cell, #5953 (shipped as a page #4646) |

## FOLDED (#5953) — the list is a feed cell, the route is a redirect

`/practitioner/host-leases` → `/me/feed?group=studio-relations&view=leases`, `replace: true` (the `ProductListPage` shape). **Since #6296**, «Оренда приміщень» is a sub-view of the merged «Студії» cell, so this redirect names that surface directly rather than bouncing through the retired `?group=leased-halls` alias (which still resolves permanently to the same place, §6a-subview). The **propose form** at `/practitioner/host-leases/new` is untouched: a create/edit surface is a form and is not folded (page-canon §6).

**The argument this file used to make against folding was wrong, and it is recorded rather than deleted.** It read: *"the fold rule is per-tenant operational work; a practitioner's grants across venues have no single tenant to fold into."* «Запити» (#5655) then shipped an **actor-scoped, cross-tenant** feed cell with no tenant guard at all, which is the counterexample — the ring binds cells per ACTOR and only some of them narrow to a tenant, so "no single tenant" was never the obstacle it was taken for. What made the fold necessary rather than merely possible is #5953's own defect: the grantee needed a cell and a badge anyway, and leaving this page beside it would have left **two competing places to answer one offer** — the failure «Оплати» was consolidated to prevent (#3478).

Everything below describes the retired page. It is kept because the cell inherits its rules — the answer-first order, the actor-scoped cross-tenant read, expiry-as-a-read, and what the grantee may NOT do — and because the reasoning is what the cell's own spec cites.

## Purpose

The grantee's half of DEC-098's consent direction: **the studio proposes, the practitioner answers**. This page is the only place the answer can be given — `AcceptHostLeaseHandler`/`DeclineHostLeaseHandler` check the acting actor against `HostLease.GranteeActorId`, and the row is `ITenantOwned` on the *studio*, so no tenant-scoped surface can express "the other party agreed". It is also where a practitioner sees **every live grant they hold, across every venue** (`IHostLeaseRepository.ListForGranteeAsync`, keyed on the actor and crossing tenants by construction).

Two questions, one screen, deliberately: *"what am I being offered?"* and *"where may I currently create?"* are the same person's view of the same aggregate at two points in its lifecycle. Splitting them would make the offer arrive somewhere the grant does not live.

## Entry point

Linked from `/practitioner/collaborations`'s header, beside the `/practitioner/rent-charges` link #4642 put there — the same ring of "my standing with studios", and the two are siblings: **a lease is the agreement, a rent charge is what the agreement has billed** (`docs/ui/pages/practitioner/rent-charges/spec.md` already names this cross-reference as pending on #4646). Always visible, like that link and unlike the Host-gated «Запросити»: a grant offered to you is a fact of your own practice, not a Host action.

## Component inventory

Hand-rolled in the same visual language as `CollaborationsPage`: `.hl-card` per lease, `.hl-status-pill`, and — for `Proposed` rows only — the two-button transition row that page already uses for its own Accept/Decline. A per-row button is a **feed** prohibition (component-canon §6b, where the dock is the single action surface); this is not a feed, and its sibling page has carried per-row transitions since #2180.

**Its own `.hl-*` prefix and its own scoped stylesheet, not the sibling's `.cl-*`** — and that is not a style preference. Blazor scopes a stylesheet to the component that declares it, so a page that borrows another's class names gets the names and **none of the rules**. Measured live 2026-08-28 with the owning page as the control: `/practitioner/collaborations` reported `.cl-shell { max-width: 560px }` and `.cl-card { padding: 16px 2px }`; this page, rendering the same class names, reported `max-width: none` and `padding: 0`. `RentChargesPage` (#4642) borrows them the same way and is unstyled today for the same reason — filed separately rather than fixed here.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text, `aria-busy="true"` — no skeleton, matching `CollaborationsPage`/`RentChargesPage`. |
| empty | Title + hint, **no CTA** — a practitioner cannot propose a lease to themselves (DEC-032/DEC-098: a teacher may not self-grant), so there is no action an empty state could offer. |
| populated | One list, ordered **answer-first** (see Behaviour), every status in it. |
| transition in flight | The acting row's two buttons disable and the acting one shows a busy label; the rest of the page stays live (`CollaborationsPage`'s `_busyId` shape). |
| transition refused | The domain message renders on the row, localized through `DomainErrorLocalizer`; the buttons re-enable — a refusal must stay retryable. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")`, matching both siblings. |

## Behaviour

- Loads every lease offered to the actor via `IHostLeaseClient.GetForGranteeAsync(actorId)` — cross-tenant by construction.
- **Ordered answer-first**: `Proposed` rows (the ones that want a decision) first, then `Active`, then the terminal ones (`Declined`/`Withdrawn`/`Ended`); within each group by `EffectiveFromUtc` ascending. The sort is by *what the reader must do*, not by recency — an offer that expires unanswered is the failure mode this page exists to prevent. No tabs or filters, matching the family's rule.
- **Accept / Decline appear on `Proposed` rows only** — asked of the domain, not assumed: `HostLease.Accept`/`Decline` both call `RequireProposed()`, so on any other status the keys would be offered-then-refused (§6b's named failure).
- **A lease is shown with its scope spelled out**: the studio's name, the hall — or the localized «вся студія» when `HallId` is null, never a raw GUID — the window as dates, and the rate via `Money.ToDisplay()`. Zero is rendered as the localized «безкоштовно», not «0.00 UAH»: DEC-098 says a zero rate means the venue hosts for free, and a currency-formatted zero reads as a missing value.
- **Expiry is a read, never a status** (DEC-098) — an `Active` lease whose `EffectiveToUtc` has passed renders a distinct localized «завершилась» pill computed from the clock, and carries no action. Writing it as a fourth stored state is exactly what the aggregate refuses to do.
- Studio name is batch-resolved once per distinct tenant in the client, mirroring `RentChargeClient.GetForPractitionerAsync`/`CollaborationClient` (#1911); it falls back to a localized label, never a GUID.

## What this page deliberately does not offer

- **No propose.** DEC-032/DEC-098: only the studio offers. The grantee's whole vocabulary here is accept, decline, and read.
- **No end/withdraw.** `EndHostLeaseHandler` and `WithdrawHostLeaseHandler` are tenant-scoped on the granting studio — this route has no tenant to act under, and giving the grantee a key the handler would refuse is the same offered-then-refused defect. Ending a live grant is the landlord's move, on `HostLeaseDetail`.
- **No counter-offer / rate negotiation.** DEC-098: one acceptance takes the window, the hall and the rate together. A counter-offer is a second lease the studio proposes, not a state on this one.

## Open

- **A grantee with several offers from one studio for the same hall** renders as several rows. The domain permits it (nothing in `HostLease.Propose` checks for an overlapping live lease) — stated here so the absence reads as a known domain question (raised on #4626), not as a missing filter on this page.
