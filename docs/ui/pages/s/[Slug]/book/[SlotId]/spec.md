# Public class booking (`/s/{Slug}/book/{SlotId}`) — page spec

| field | value |
|---|---|
| **Route** | `/s/{Slug}/book/{SlotId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | **auth** — the one route in this facet that requires sign-in; every sibling public route (`/p/{slug}`, `/s/{slug}/classes`, `/pages/…`) is anonymous browsing (page-canon §8: "browsing is anonymous; **booking** is `[Authorize]` — the conversion point"). |
| **Archetype** | Tenant-Mobile (conversion surface, cf. `archetypes.md` "booking flow") |
| **Mockup** | *(none yet — closest visual canon is `pages/me/event/[SlotId]/mockup.html`, page-canon §8a)* |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The conversion point of the public discovery funnel: an anonymous visitor browsing `/s/{slug}/classes` who taps "Book" lands here, is required to sign in (`ReturnUrl` round-trips back to this exact slot after auth), and confirms a booking. This is the closest implementation to page-canon §8a's **"Event detail + registration"** pattern, though narrower in scope (no payment step yet — see Discrepancies).

## Domain grounding (do not invent entities)

- Slot detail: `IPublicScheduleClient.GetSlotDetailAsync(Slug, SlotId)` → `PublicSlotDetail` (or `null` → not-found).
- Booking creation: `CreateBookingHandler.HandleAsync(CreateBookingCommand)` (`FlowOS.Modules.Booking.Application.Commands`) — the actual Booking-context aggregate boundary; this page is a thin Web-layer caller, not where booking invariants live.
- Tenant suspension check: `ITenantStatusQuery.GetStatusAsync(Slot.TenantId)` is queried **at confirm time** (not at page load) and passed into the command as a `suspended` flag — the domain, not this page, decides what a suspended tenant means for the booking.
- Domain error surface: `InvalidOperationException` with a dot-namespaced message key (per AGENTS.md domain-error convention) — `booking.class_is_full`, `booking.duplicate_active_booking`, `tenant.suspended` are the three keys this page maps to localized copy; anything else falls to a generic error message.
- **Booking ≠ payment** (page-canon §8a): confirming here only creates a `Booking` record — presence constitutes the act. This page has **no payment step at all** (no "pay now / pay after" choice as §8a's canonical pattern describes) — see Discrepancies.

## Component inventory

Slot summary card (`bk-slot-card` — time · title · studio name · availability) reused across all four render states with a `--confirmed` modifier for the success state. Single primary action button (`bk-confirm-btn`, plain — not yet the canon lit-key Button per component-canon §3, see Discrepancies). Rich SEO head: `Event` and `BreadcrumbList` JSON-LD (no `ServiceList` here, that's the classes-listing page).

## Behaviour — state machine (`BookState`: Loading → Ready | NotFound → Success)

1. **Loading** — initial slot fetch in flight.
2. **NotFound** — slot doesn't resolve (deleted, wrong studio, bad id) → error box + "back to classes" link, no retry.
3. **Ready** — slot card + availability copy (same urgent-threshold rule as the classes-listing page, `Available <= 2`) + a single Confirm button. On tap:
   - Resolves the current user id off the cascading auth state (guard: no-op if `null` — meaning an unauthenticated hit is only possible if the `[Authorize]` gate itself is somehow bypassed; this is a defensive check, not the primary auth boundary).
   - Queries live tenant status, then calls `CreateBookingHandler` with `(TenantId, ClientId, SlotId, Capacity, suspended)`.
   - Success → **Success** state. Domain `InvalidOperationException` → inline error box (mapped by message key, see Domain grounding) and the user stays on **Ready** to retry.
4. **Success** — confirmation checkmark + the same slot card (now `--confirmed`) + "back to classes" link. No further action (no "add to calendar", no receipt, no next-step CTA).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain "Loading…" text, not a skeleton — same gap as the sibling public routes. |
| unauthorized (401) | Handled **upstream** by the `[Authorize]` attribute + ASP.NET's challenge redirect to sign-in with `ReturnUrl` — this page's own code never sees an unauthenticated request; page-canon's "redirect to sign-in preserving return URL" requirement is satisfied at the framework level, not in this component. |
| validation failure | N/A — no form fields to validate, single confirm action. |
| mutation pending | `_isSubmitting` disables the Confirm button and swaps its label to a localized "Submitting…" — this is the **one page in the whole facet** that correctly implements the mutation-pending row (contrast with sign-in, forgot/reset-password, sign-out, activate, onboarding-host, all of which lack this). |
| mutation success | Success state, as above. |
| mutation failure | Inline error box mapped from the domain exception's message key; state stays Ready so the user can retry without re-navigating or losing the slot context. |

## Discrepancies / backlog

- **No payment step.** Page-canon §8a's canonical "Event detail + registration" pattern describes a register sheet offering pay-timing (**візит з абонемента / оплатити зараз / оплатити після**) — this page implements none of that; it is booking-only. Confirm scope with product before treating this as a defect vs. deliberate MVP narrowing (Payment & accept, §8a, may simply not be wired to the *public* funnel yet, only the admin-side Payments flow).
- **No cancel/trust-reflection hooks** — §8a states "from registration the student is a trust actor: the cancel sheet warns that cancelling without a reason may affect trust." This page has no cancel action at all (booking, once confirmed, offers no in-page way to cancel) and no post-act trust-reflection linkage.
- Confirm button is a plain `<button class="bk-confirm-btn">`, not the canon lit-key (`--take` text + underline + glow, no fill) — component-canon §3 violation shared with most of this facet's forms.
- Loading state is plain text, consistent gap across all public routes in this facet.
- The generic "Booking.Error.Generic" fallback for any unmapped domain-error key means a new invariant added to the Booking module (e.g. a future `booking.tenant_capacity_exceeded`) silently degrades to a generic message until this page's `switch` is updated — worth flagging to whoever owns the Booking module's error keys so this page's mapping gets revisited when new keys are added.
