# Practitioner host leases (`/practitioner/host-leases`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/host-leases` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/HostLeasesPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | `[Authorize]` (any authenticated) + `PractitionerGateLayout` |
| **Archetype** | Cross-tenant list (`/practitioner/*` family — `CollaborationsPage`, `RentChargesPage`), not a Стрічка feed cell. The fold rule (page-canon §6, "a management list is a feed cell") is per-tenant operational work; a practitioner's grants **across venues** have no single tenant to fold into. Tenant-Desktop: variable-height record rows, container widens to 900px at desktop, stays single-column (no master-detail — page-canon §8 "Tenant-Desktop for a self-contained list/record surface", #4970). |
| **Mockup** | `./mockup.html` |
| **Status** | spec-first, not yet implemented (#4646, following #4626's domain-only `HostLease`/DEC-098) |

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
