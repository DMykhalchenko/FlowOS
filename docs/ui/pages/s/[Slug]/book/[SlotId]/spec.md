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
- Domain error surface: `InvalidOperationException` with a dot-namespaced message key (per AGENTS.md domain-error convention) — `booking.class_is_full`, `booking.duplicate_active_booking`, `tenant.suspended`, and `booking.instructor_cannot_book_own_class` (#3006) are the four keys this page maps to localized copy; anything else falls to a generic error message.
- Teaching a class is not booking it (#3006): `Booking.Create` refuses a seat to the slot's own instructor, resolved actor-to-actor (the booker's `PlatformActorId` vs `StudioInstructor.LinkedActorId`, DEC-032). The page does not decide this and does not pre-hide the action — it asks Scheduling for the boolean and lets the domain refuse, so the same rule holds on every other entry point (public API, admin, Telegram, reschedule) rather than living in this screen. #2719 fixed only the *button* on the event-detail surface; the rule itself did not exist until #3006.
- **Booking ≠ payment** (page-canon §8a): confirming here creates a `Booking` record — presence constitutes the act — and payment is a *separate* fact hung off it. The two are deliberately not fused: the spot is reserved first and the charge follows (book-then-pay), so an abandoned or failed payment leaves a real booking to settle at the studio rather than losing the seat. This is why the return-from-payment state (#2982) can state the booking with certainty while the payment is still in flight.

## Component inventory

Slot summary card (`bk-slot-card` — time · title · studio name · **directions** · availability) reused across all four render states with a `--confirmed` modifier for the success state.

**Directions (#3522, TRC-GOOGLE-MAPS-005).** A «Прокласти маршрут» link inside the slot card, directly under the studio name, deep-linking to `https://www.google.com/maps/dir/?api=1&destination=<street>, <locality>`. Construction, presence rule and the reasoning for a deep link over the Directions API are defined once in the classes page's spec (`docs/ui/pages/s/[Slug]/classes/spec.md` → *Directions*) — this page follows it rather than restating it, so the two cannot drift.

Two things specific to this page:

- **It renders in every state the card renders in, including Success and Returned**, and that is where it earns its place: the moment a student most wants directions is right after «Заброньовано», when the alternative is navigating back to the studio page to look for a link. Putting it only on the pre-booking state would place it where the student is still deciding *whether* to come, not *how* to get there.
- **It needs the studio's address, which the slot detail does not carry.** The page loads it with the same `GetStudioNapProfileAsync(Slug)` call the classes page uses, keyed on the route's own slug — no change to `PublicSlotDetail`, and no second source of truth for a studio's address. The load is independent of the slot fetch: if it returns nothing, the card renders exactly as it does today, since the presence rule already omits the link when there is no usable address. Single primary action button (`bk-confirm-btn`, plain — not yet the canon lit-key Button per component-canon §3, see Discrepancies). Rich SEO head: `Event` and `BreadcrumbList` JSON-LD (no `ServiceList` here, that's the classes-listing page), plus a `<meta name="description">` naming the slot and studio (`Book {Title} at {StudioName} on FlowOS`) — the gap flagged in #3606, where this page carried JSON-LD but no meta description.

## Behaviour — state machine (`BookState`: Loading → Ready | NotFound → Success | PayRedirect | Returned)

1. **Loading** — initial slot fetch in flight.
2. **NotFound** — slot doesn't resolve (deleted, wrong studio, bad id) → error box + "back to classes" link, no retry.
3. **Ready** — slot card + availability copy (same urgent-threshold rule as the classes-listing page, `Available <= 2`), the pay-timing step when one applies, and a single Confirm button. On tap:
   - Resolves the current user id off the cascading auth state (guard: no-op if `null` — meaning an unauthenticated hit is only possible if the `[Authorize]` gate itself is somehow bypassed; this is a defensive check, not the primary auth boundary).
   - Queries live tenant status, resolves the tenant's CRM client for this actor (DEC-032/#2965 — never the raw actor id), then calls `CreateBookingHandler`.
   - **Book-then-pay:** the spot is reserved *before* any charge, so a booking that fails its own guards (full, duplicate, suspended tenant) never reaches a payment.
   - Not paying online → **Success**. Paying online → **PayRedirect**. Domain `InvalidOperationException` → inline error box (mapped by message key, see Domain grounding) and the user stays on **Ready** to retry.
4. **Success** — confirmation checkmark + the same slot card (now `--confirmed`) + "back to classes" link.
5. **PayRedirect** (#2950/#2951) — the spot is held; a native form POST hands the student to LiqPay's hosted checkout. Scriptless by construction: no inline script, so the CSP stays at `script-src 'self'` and no third-party origin is admitted.
6. **PayRedirect is also a LOAD state, not only a click result** (#3637). On load, a visitor who already holds a confirmed booking for this slot with money still owed on it re-enters **PayRedirect** with a working checkout, instead of being shown the ordinary booking form. Before this, `BookState.PayRedirect` was assigned in exactly one place — inside `ConfirmAsync` — so the pay form existed only in the memory of one component instance: a reload, a back-navigation, a dropped circuit, a closed tab or a phone call mid-checkout lost it permanently, leaving the seat held and the order owed with no way to reach either. The load path resolves the booking with `IEventDetailClient.GetMyBookingIdAsync` and the money with `GetBookingPaymentStateAsync`, the same two calls `/me/event/{SlotId}` uses (#3402) — reused rather than restated, so the two surfaces cannot answer the same question differently.
   - **It resumes; it never re-charges.** The checkout handed back is the *same* attempt, re-derived from the payment row that already exists under this booking's reference — no second payment row, no second order, no second provider reference. This is the constraint, not an optimisation: an online payment's provider-facing reference is unique per tenant (ADR-0017), so a recovery that opened a *fresh* checkout would either be refused outright (`payment.order_id_exists`) or, if that guard were relaxed, become a double-charge generator wearing a bug fix.
   - A booking with nothing owed (free, trial, membership-drawn, or already settled) does **not** divert here — it falls through to the ordinary states, because it has no payment to resume.
7. **Returned** (#2982) — where LiqPay's `ReturnUrl` lands. **The redirect and the settlement are independent**: the student's own browser brings them back, while `POST /payments/callback` settles the charge server-side — possibly later, possibly failing. So this state states the **booking** flatly (it is certain — it was reserved before the charge) and reports the **payment** from the actual payment record: settled, still processing, or failed. It must never infer "paid" from the mere fact that the student returned. Before #2982 the return went to `/s/{slug}/classes` — the plain class list, which answered the one question the student had ("did that work?") with silence.
   - **The `booked=` id is an input, not a credential.** It arrives in a URL a third party handed to the browser, so the page admits it only after checking *both* that the signed-in student owns that booking **and that the booking is for this slot**. Ownership alone is insufficient: pairing one's own cheap booking with an expensive slot's id would render that class's title, time and price above a "paid" line — a screenshot that reads as a receipt for a class nobody paid for. Nothing server-side is corrupted by that, which is precisely why it would go unnoticed; the damage lands on whoever reads the screen at the door. Either check failing falls through to the ordinary **Ready** state, which is also the right answer to a stale or mistyped link.
   - **The receipt line reports the amount CHARGED**, read off the payment record — never the slot's current price. The two can drift apart, and only one of them is a fact.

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

- ~~**No payment step.**~~ **RESOLVED (#2950/#2951, reconciled here by #2982.)** The page carries the pay-timing step and online prepay. The discrepancy stood for two releases after the feature shipped, and the spec still read "this page implements none of that" while the code did — a reminder that a spec nobody updates does not stay merely incomplete, it becomes actively wrong.
  - The flow offered is resolved by `BookingPaymentFlowResolver` from three inputs: the studio's payment-timing policy, whether the class is **priced**, and whether an online provider is **connected**. All three must hold for online payment to appear; any one failing collapses to pay-at-studio. That collapse is currently **silent to the studio owner** — tracked as #2981.
- **An EXPIRED attempt is still unpayable** (#3637 follow-up). `PaymentExpiryWorker` flips a checkout still Pending after 24h to `Expired`. The resume above deliberately covers `Pending` only, so a student returning after a day gets no pay control — the seat stays held and the order stays owed, exactly as before. Resuming an expired one is safe on the money axis (same row, same order, and `Payment.IsSettleable` already admits `Expired`), but whether LiqPay still honours a hosted checkout for an order it saw a day ago is a provider question this repo cannot answer from source. Closing it properly means giving each attempt its own provider-facing reference — which ADR-0017 already declares as the target shape — so it is filed as **#3655** rather than guessed at here.
- **No cancel/trust-reflection hooks** — §8a states "from registration the student is a trust actor: the cancel sheet warns that cancelling without a reason may affect trust." This page has no cancel action at all (booking, once confirmed, offers no in-page way to cancel) and no post-act trust-reflection linkage.
- Confirm button is a plain `<button class="bk-confirm-btn">`, not the canon lit-key (`--take` text + underline + glow, no fill) — component-canon §3 violation shared with most of this facet's forms.
- Loading state is plain text, consistent gap across all public routes in this facet.
- The generic "Booking.Error.Generic" fallback for any unmapped domain-error key means a new invariant added to the Booking module (e.g. a future `booking.tenant_capacity_exceeded`) silently degrades to a generic message until this page's `switch` is updated — worth flagging to whoever owns the Booking module's error keys so this page's mapping gets revisited when new keys are added. **This has now happened once**: #3006 added `booking.instructor_cannot_book_own_class`, and the mapping was updated in the same change — a teacher shown "щось пішло не так" would read a deliberate refusal as a system fault and retry it. The prediction was right, so the note stays: the next key will land the same way unless whoever adds it reads this.
