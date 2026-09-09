# Public class booking (`/s/{Slug}/book/{SlotId}`) — page spec

| field | value |
|---|---|
| **Route** | `/s/{Slug}/book/{SlotId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | **mixed** (#3794) — loading and the not-found/already-started refusals are anonymous browsing, same as every sibling public route (`/p/{slug}`, `/s/{slug}/classes`, `/pages/…`); only a genuinely bookable slot requires sign-in, at which point the page redirects to `/account/sign-in?returnUrl=…` itself. The attribute is now `[AllowAnonymous]`, not `[Authorize]` — this app has a **default authorization policy requiring an authenticated user unless a page opts out** (the same reason `StudioClassesPage.razor` and every other anonymous route in this facet carries `[AllowAnonymous]`), so removing `[Authorize]` alone does nothing: without `[AllowAnonymous]`, `AuthorizeRouteView`'s own `NotAuthorized` branch (`RedirectToSignIn.razor`) still redirects an anonymous visitor before this component's code ever runs — caught live (#3794): the component test suite passed with this omission, because it renders `BookingPage` directly and never exercises `AuthorizeRouteView`; only a real request against a running server showed the redirect firing with the component's own `OnParametersSetAsync` never reached. Page-canon §8's "browsing is anonymous; booking is the conversion point" still holds; what changed is *where* the wall sits, not that it exists. |
| **Archetype** | Tenant-Mobile (conversion surface, cf. `archetypes.md` "booking flow") |
| **Mockup** | [`mockup.html`](mockup.html) — the five card-bearing states; the field said *(none yet)* until #5445, after the file had existed for some time |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The conversion point of the public discovery funnel: an anonymous visitor browsing `/s/{slug}/classes` who taps "Book" lands here, is required to sign in (`ReturnUrl` round-trips back to this exact slot after auth), and confirms a booking. This is the closest implementation to page-canon §8a's **"Event detail + registration"** pattern, though narrower in scope (no payment step yet — see Discrepancies).

## Who the seller is (DEC-094 rule 6, #4553)

This page is a payment surface, and naming the wrong seller on one is a legal statement, not a copy
bug. **The class's public offer is the event OWNER's, and ПРРО (fiscalization) is the owner's
obligation — never FlowOS's.** FlowOS is not a marketplace or a merchant of record here: each event
owner connects their own payment-provider credential (`PaymentProviderConnection`, ADR-0019), and the
charge settles to that connection. The only offer FlowOS itself is party to is the platform
subscription's own Публічна оферта, linked from the `/pricing` footer (`docs/ui/pages/pricing/spec.md`)
— that document does not, and must not, cover this booking's class.

**This page currently states none of this to the student**, and there is nothing to fix in the UI
today: the checkout is the owner's connected provider's own hosted page (LiqPay or monobank — state 5,
PayRedirect, #5047), so the seller-identity disclosure a card acceptor is required to show lives in
*that* provider's own checkout, keyed to the owner's own merchant credential — not in FlowOS's booking
flow. The canon obligation this section discharges is
narrower and prior to any screen: **whoever owns the event, in DEC-094's sense (see
`docs/ui/pages/admin/schedule/new/spec.md`'s ownership note), is the seller this page's payment step
acts on behalf of.** Today that is always the studio (no temporary-host-role grant exists yet), so
every booking on this page settles to the studio's own connection and the studio's own PRRO obligation
— consistent with what ships, and revisited the day a teacher can own an event they didn't host.

## Domain grounding (do not invent entities)

- Slot detail: `IPublicScheduleClient.GetSlotDetailAsync(Slug, SlotId)` → `PublicSlotDetail` (or `null` → not-found).
- Booking creation: `CreateBookingHandler.HandleAsync(CreateBookingCommand)` (`FlowOS.Modules.Booking.Application.Commands`) — the actual Booking-context aggregate boundary; this page is a thin Web-layer caller, not where booking invariants live.
- Tenant suspension check: `ITenantStatusQuery.GetStatusAsync(Slot.TenantId)` is queried **at confirm time** (not at page load) and passed into the command as a `suspended` flag — the domain, not this page, decides what a suspended tenant means for the booking.
- Domain error surface: `InvalidOperationException` with a dot-namespaced message key (per AGENTS.md domain-error convention) — `booking.class_is_full`, `booking.duplicate_active_booking`, `tenant.suspended`, and `booking.instructor_cannot_book_own_class` (#3006) are the four keys this page maps to localized copy; anything else falls to a generic error message.

- **Payment refusals are mapped in three tiers, not two** (#3881). `payment.provider_not_connected`,
  `payment.liqpay_public_key_missing`, and `platform.pro_required` (#4564 — a lapsed Pro subject opening a
  brand-new checkout; an order already provisioned before the lapse is unaffected) share one message — to a
  student the studio's missing credential, its incomplete one, and its lapsed subscription are the same
  event: online payment cannot be taken right now, and retrying will not change that.
  `payment.liqpay_demo_credential` gets its **own**: a seeded demo
  tenant (`demo-stand`, and the trial-class fixture) is publicly listable like any real studio, so an
  anonymous visitor does reach its checkout, and "not available right now" would invite them to wait for
  something that will never happen. Before this the page did not refuse at all: the placeholder key passed
  the empty-key guard, the form generated and POSTed, and **LiqPay** answered — a raw
  `public_key_not_found` page on `liqpay.ua`, in Ukrainian whatever the visitor's locale, with a technical
  code in the URL and no way back into FlowOS. The refusal is now the app's, in the app, in the reader's
  language.
- Teaching a class is not booking it (#3006): `Booking.Create` refuses a seat to the slot's own instructor, resolved actor-to-actor (the booker's `PlatformActorId` vs `StudioInstructor.LinkedActorId`, DEC-032). The page does not decide this and does not pre-hide the action — it asks Scheduling for the boolean and lets the domain refuse, so the same rule holds on every other entry point (public API, admin, Telegram, reschedule) rather than living in this screen. #2719 fixed only the *button* on the event-detail surface; the rule itself did not exist until #3006.
- **Booking ≠ payment** (page-canon §8a): confirming here creates a `Booking` record — presence constitutes the act — and payment is a *separate* fact hung off it. The two are deliberately not fused: the spot is reserved first and the charge follows (book-then-pay), so an abandoned or failed payment leaves a real booking to settle at the studio rather than losing the seat. This is why the return-from-payment state (#2982) can state the booking with certainty while the payment is still in flight.

## Component inventory

Slot summary card (`bk-slot-card` — time · title · studio name · **directions** · availability) reused across all four render states with a `--confirmed` modifier for the success state.

**Cover band (#5445).** The card opens with a full-bleed 16:9 photograph — `PublicSlotDetail.ImageUrl`,
the slot's own cover else its hall's photo (`GetAvailableSlotsHandler.ImageUrl`, #3884) — clipped to the
card's own radius, `object-fit: cover`, lazy-loaded, `alt=""`. Until #5445 that field reached only this
page's `og:image`, so a link shared into a messenger showed a photograph the page it opened did not
contain; this is the conversion surface of a funnel that has no ratings and no reviews to argue with, so
what the room actually looks like is the strongest evidence it has.

**Full width here, a 72×72 thumbnail on the schedule it came from** — the rule and its reasoning are
stated once, in the classes page's spec (`docs/ui/pages/s/[Slug]/classes/spec.md` → *Cover image*), and
followed rather than restated here, the same arrangement *Directions* below uses. Two things are this
page's own:

- **It renders in every state the card renders in**, including Success, Returned and PayRedirect — the
  card is one component, and a student looking at «Заброньовано» is being shown the place they just
  committed to going.
- **Absent is absent.** `ImageUrl is null` renders no band, no placeholder tile and no reserved height —
  the card is exactly what it is today. This is the one point where the band deliberately differs from
  `EventDetail`'s otherwise identical hero (`.ev-hero-photo--empty`, #2095), which keeps a placeholder;
  the reasoning is in the classes spec's section, and it applies to a single card as much as to a list —
  a grey tile above a class the studio simply never photographed states nothing and costs a screen of
  height at the moment the visitor is deciding.

**Directions (#3522, TRC-GOOGLE-MAPS-005).** A «Прокласти маршрут» link inside the slot card, directly under the studio name, deep-linking to `https://www.google.com/maps/dir/?api=1&destination=<street>, <locality>`. Construction, presence rule and the reasoning for a deep link over the Directions API are defined once in the classes page's spec (`docs/ui/pages/s/[Slug]/classes/spec.md` → *Directions*) — this page follows it rather than restating it, so the two cannot drift.

Two things specific to this page:

- **It renders in every state the card renders in, including Success and Returned**, and that is where it earns its place: the moment a student most wants directions is right after «Заброньовано», when the alternative is navigating back to the studio page to look for a link. Putting it only on the pre-booking state would place it where the student is still deciding *whether* to come, not *how* to get there.
- **It needs the studio's address, which the slot detail does not carry.** The page loads it with the same `GetStudioNapProfileAsync(Slug)` call the classes page uses, keyed on the route's own slug — no change to `PublicSlotDetail`, and no second source of truth for a studio's address. The load is independent of the slot fetch: if it returns nothing, the card renders exactly as it does today, since the presence rule already omits the link when there is no usable address. **Trial-offer badge (`.bk-trial-badge`, #3269/#3767; canon backfilled #4913).** Rendered inside `bk-slot-card`, directly below the availability/directions rows, when `_trial.TrialApplies` — the same `TrialEligibilityLookup.ResolveAsync` read (`ResolveTrialEligibilityAsync`) `EventDetail`'s own `.ev-trial-badge` reads from, gated the same way: `Slot.PriceKopecks is > 0`, a non-empty `Slot.Discipline`, a signed-in viewer resolvable to a `PlatformActorId`, and no prior confirmed booking in that discipline (a returning student sees no badge and pays normally). **Outlined, never filled** — `--take-ink` text on an inset `--take` border, no background — reporting an offer, not competing with the Confirm button, mirroring `EventDetail`'s badge exactly (component-canon's outlined-badge convention).

Two wordings, chosen by `_trial.IsDiscounted` (`TrialEligibility.IsDiscounted`, true only when `TrialApplies` **and** the tenant's trial policy mode is `Discounted` rather than `Free` — `TrialEligibilityLookup.cs`):

| `_trial.IsDiscounted` | Localizer key | Text (uk / en) |
|---|---|---|
| `false` (Free mode) | `Detail.TrialBadge` | «Безкоштовне пробне» / "Free trial" |
| `true` (Discounted mode) | `Detail.DiscountedTrialBadge` | «Знижка на перше заняття» / "Discounted first class" |

**The two wordings must not be interchangeable** (#3767): "free trial" is false the moment the policy is Discounted, and the price shown for the booking (`EffectivePriceKopecks` — `_trial.DiscountedPriceKopecks` when discounted, else `Slot.PriceKopecks`) is a real, non-zero charge, so pairing the Free wording with that price would read as a contradiction on the same card. This is the one surface in the codebase that renders both wordings — `EventDetail.razor`'s `.ev-trial-badge` always shows the Free wording regardless of mode (a gap tracked as #5000, not fixed by either #3767 or this backfill), so this page and `EventDetail` currently disagree on a Discounted-mode trial's badge text for the same booking.

Single primary action button (`bk-confirm-btn`, plain — not yet the canon lit-key Button per component-canon §3, see Discrepancies). Rich SEO head: `Event` and `BreadcrumbList` JSON-LD (no `ServiceList` here, that's the classes-listing page), plus a `<meta name="description">` naming the slot and studio (`Book {Title} at {StudioName} on FlowOS`) — the gap flagged in #3606, where this page carried JSON-LD but no meta description.

## Behaviour — state machine (`BookState`: Loading → Ready | NotFound | AlreadyStarted | SignInRequired → Success | PayRedirect | Returned)

1. **Loading** — initial slot fetch in flight.
2. **NotFound** — slot doesn't resolve (deleted, wrong studio, bad id) → error box + "back to classes" link, no retry. As of #3745, a tenant whose booking-acceptance gate (`Tenant.BookingOpensAtUtc`) has not yet passed reads the same way: `PublicScheduleClient.GetSlotDetailAsync` returns a null `Detail` for a gated tenant, so a direct visit to this route (a shared link, a stale bookmark) refuses server-side identically to a deleted slot — the page cannot distinguish "no such slot" from "not open yet", by design, the same one-message posture the studio 404 already uses.
2a. **AlreadyStarted** (#3794) — the one refusal reason that *does* earn its own message, carved out of the NotFound bucket above: a real, still-`BookingOpen` slot whose `StartUtc` has passed. Distinct error box copy ("Це заняття вже відбулося") + the same "back to classes" link, no retry. This is deliberately narrower than "any unbookable slot" — a cancelled slot, a not-yet-open tenant, and a missing slot all still fold into the plain NotFound message above; only "the exact thing #3747's reporter walked into" gets named, because naming every unbookable reason would just re-create the wall of copy #3745 chose not to build.
2b. **SignInRequired** (#5030) — the auth wall from #3794 still stands (booking requires an account), but it no longer navigates an anonymous visitor away from a page they have not seen. Once the public lookup resolves a genuinely bookable slot and the cascading `AuthenticationState` says unauthenticated, the page renders the same slot card every other state renders — time, title, studio, directions, price (or «Безкоштовно»), seats-remaining — followed by a sign-in prompt and a `Booking.SignInCta` link to `/account/sign-in?returnUrl=…`. Before this, the redirect fired inside `OnParametersSetAsync` with the slot still unassigned, so an anonymous visitor arriving from `/p/{slug}` or `/s/{slug}/classes` never saw this page at all — landing instead on a bare, contextless sign-in form (#5030's report: 738 chars, zero occurrences of the class name, price, or "Записат"). The state deliberately skips the pay-timing step, membership lookup and trial-eligibility resolution — all three need a signed-in actor to answer honestly, and none of them gate whether the visitor can see what they clicked on.

3. **Ready** — slot card + availability copy (same urgent-threshold rule as the classes-listing page, `Available <= 2`), the pay-timing step when one applies, and a single Confirm button. Reaching Ready requires sign-in (#3794/#5030): the page checks the cascading `AuthenticationState` after the NotFound/AlreadyStarted checks, same as SignInRequired above; an authenticated visitor proceeds straight to Ready, so the two states share the same slot-detail read and studio-address load, run once, before the auth branch.

   **A usable membership overrides the pay-timing step entirely (#4022).** Resolved read-only (`Clients.FindByLinkedActorAsync` → `UsableMembershipLookup.FindForAsync`, never minting a CRM client just to check) before Ready renders. When the signed-in viewer holds a membership `GetUsableMembershipQuery` would draw on today, the page states `Booking.MembershipCovers` ("Your active membership covers this class") instead of the slot's full price, and no pay-method question is asked — `PayFlow` collapses to `StudioOnly` regardless of the studio's payment-timing policy, so Confirm needs no choice and never opens an online checkout. Before this fix the price/pay-choice step ignored membership coverage entirely: it showed the full price and a required pay-method radiogroup whose neither option was true for this booking, and pressing Confirm with no option picked (`CanConfirm` required `_payChoice != PayChoice.None`) silently did nothing. `ConfirmAsync`'s own membership lookup (`UsableMembership.FindForAsync`, keyed off the CRM client id resolved via `ResolveOrCreateLinkedClientHandler`) was already correct — the booking *is* drawn from the membership and the payments order *is* provisioned for 0 kopecks — so the defect was pre-confirm display only, never the domain write.

   On tap:
   - Resolves the current user id off the cascading auth state (guard: no-op if `null` — the page's own OnParametersSetAsync redirect above is the primary auth boundary now; this is a defensive check against the auth state changing, e.g. a session expiring, between that redirect and the tap).
   - Queries live tenant status, resolves the tenant's CRM client for this actor (DEC-032/#2965 — never the raw actor id), then calls `CreateBookingHandler`.
   - **Book-then-pay:** the spot is reserved *before* any charge, so a booking that fails its own guards (full, duplicate, suspended tenant) never reaches a payment.
   - Not paying online → **Success**. Paying online → **PayRedirect**. Domain `InvalidOperationException` → inline error box (mapped by message key, see Domain grounding) and the user stays on **Ready** to retry.
4. **Success** — confirmation checkmark + the same slot card (now `--confirmed`) + "back to classes" link.
5. **PayRedirect** (#2950/#2951) — the spot is held; the student is handed to the owner's connected provider's hosted checkout. Which provider is decided server-side (`GenerateOnlineCheckoutHandler`, #5047) by which ONLINE rail the owner actually has Connected — LiqPay when both are, monobank when only monobank is — never assumed. Both are scriptless by construction, so the CSP stays at `script-src 'self'` and no third-party origin is admitted: **LiqPay** renders a native `<form method="post">` to `https://www.liqpay.ua/api/3/checkout` carrying the signed `data`/`signature` payload; **monobank** renders a plain `<a>` link to the hosted invoice `PageUrl` monobank minted (a redirect the student's own click performs, not an auto-navigate — the page never fires a client-side redirect on render, which would need script). Before #5047, every checkout on this page was generated against `PaymentProvider.LiqPay` unconditionally, so an owner connected only to monobank (a working, visibly-offered "Оплатити" button per #5014) had every checkout refused with `payment.provider_not_connected` — the button was real, the charge was not.
6. **PayRedirect is also a LOAD state, not only a click result** (#3637). On load, a visitor who already holds a confirmed booking for this slot with money still owed on it re-enters **PayRedirect** with a working checkout, instead of being shown the ordinary booking form. Before this, `BookState.PayRedirect` was assigned in exactly one place — inside `ConfirmAsync` — so the pay form existed only in the memory of one component instance: a reload, a back-navigation, a dropped circuit, a closed tab or a phone call mid-checkout lost it permanently, leaving the seat held and the order owed with no way to reach either. The load path resolves the booking with `IEventDetailClient.GetMyBookingIdAsync` and the money with `GetBookingPaymentStateAsync`, the same two calls `/me/event/{SlotId}` uses (#3402) — reused rather than restated, so the two surfaces cannot answer the same question differently.
   - **It resumes; it never re-charges.** The checkout handed back is the *same* attempt, re-derived from the payment row that already exists under this booking's reference — no second payment row, no second order, no second provider reference. This is the constraint, not an optimisation: an online payment's provider-facing reference is unique per tenant (ADR-0017), so a recovery that opened a *fresh* checkout would either be refused outright (`payment.order_id_exists`) or, if that guard were relaxed, become a double-charge generator wearing a bug fix.
   - A booking with nothing owed (free, trial, membership-drawn, or already settled) does **not** divert here — it falls through to the ordinary states, because it has no payment to resume.
     - **This line was written before it was true, and that is why #3674 stayed hidden (#3678).** "Trial" was added to the list by symmetry with membership, which *had* been read off the code. It was not true: `BookingConfirmed` carried no trial marker, so `OrderOnBookingConfirmedHandler` could not skip a trial no matter what this spec claimed — a free trial on a priced class was provisioned a full-price order and shown a working «Оплатити 350.00 UAH». It is true as of #3674, which put `IsTrial` on the event. Stated here because a spec is where the next person takes the rule from: a plausible sentence in the place people consult does not merely fail to help, it **answers the question and stops the reading**.
   - **The test is "the system can NAME the debt", and that is deliberately narrower than "money may be owed".** The divert asks `OwesPayment` — an outstanding balance on a *provisioned order* — not `CanPay`, which reads a **missing** order as "may be owed" because only the caller knows the price. The narrower test is chosen knowingly, and it costs something in both directions:
     - *What it used to buy:* a booking drawn from a membership used to provision no order at all (`OrderOnBookingConfirmedHandler` returned early on `MembershipId`), so the looser test would have offered «Сплатити» for a class the membership already covered — and **taking that key provisions the order and makes the debt real**. **#3656 closed this at the domain level, going forward**: the handler now provisions a ZERO-debt order for a membership-drawn, trial, or unpriced booking instead of leaving no row, so `GenerateLiqPayCheckoutHandler`'s own settled-order check refuses a second charge on its own for any booking confirmed after that fix shipped. The class narrows rather than closes — a booking of that shape confirmed *before* #3656 still has no order row (the handler never ran again for it), so this guard remains load-bearing for those rows and for the drain window below, not merely a belt-and-suspenders leftover.
     - *What it costs:* a booking that genuinely owes money but has **no order row** is not diverted either, and its «Оплатити» key is withheld on `/me/event` too. That class is not empty: confirmed unpaid bookings created before the order aggregate shipped (#3478, 2026-07-30 — its migration backfills one order per existing *payment*, not per booking), and the outbox drain window of a few seconds after a confirm — the only remaining way a just-confirmed booking has no order row, now that #3656 removed every early-return that skipped provisioning one. Those students are in the state #3637 reports, and the recovery is the studio taking payment on site.
     - The asymmetry is the point: the first failure spends a student's money and cannot be undone by them; the second withholds a convenience and has a human fallback.
7. **Returned** (#2982) — where LiqPay's `ReturnUrl` lands. **The redirect and the settlement are independent**: the student's own browser brings them back, while `POST /payments/callback` settles the charge server-side — possibly later, possibly failing. So this state states the **booking** flatly (it is certain — it was reserved before the charge) and reports the **payment** from the actual payment record: settled, still processing, or failed. It must never infer "paid" from the mere fact that the student returned. Before #2982 the return went to `/s/{slug}/classes` — the plain class list, which answered the one question the student had ("did that work?") with silence.
   - **The `booked=` id is an input, not a credential.** It arrives in a URL a third party handed to the browser, so the page admits it only after checking *both* that the signed-in student owns that booking **and that the booking is for this slot**. Ownership alone is insufficient: pairing one's own cheap booking with an expensive slot's id would render that class's title, time and price above a "paid" line — a screenshot that reads as a receipt for a class nobody paid for. Nothing server-side is corrupted by that, which is precisely why it would go unnoticed; the damage lands on whoever reads the screen at the door. Either check failing falls through to the ordinary **Ready** state, which is also the right answer to a stale or mistyped link.
   - **The receipt line reports the amount CHARGED**, read off the payment record — never the slot's current price. The two can drift apart, and only one of them is a fact.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain "Loading…" text, not a skeleton — same gap as the sibling public routes. |
| unauthorized (401) | Handled **in this component** (#3794, reversing the prior framework-level answer): the page loads publicly, and only once the slot resolves as genuinely bookable does it check the cascading `AuthenticationState`. **#5030** — it no longer navigates away: it renders **SignInRequired** (the slot card + a `Booking.SignInCta` link to `/account/sign-in?returnUrl=…`), so the visitor sees what they clicked on before being asked to sign in. Page-canon's "preserve the return URL" requirement is still satisfied via the link's `returnUrl` query param. |
| validation failure | N/A — no form fields to validate, single confirm action. |
| mutation pending | `_isSubmitting` disables the Confirm button and swaps its label to a localized "Submitting…" — this is the **one page in the whole facet** that correctly implements the mutation-pending row (contrast with sign-in, forgot/reset-password, sign-out, activate, onboarding-host, all of which lack this). |
| mutation success | Success state, as above. |
| mutation failure | Inline error box mapped from the domain exception's message key; state stays Ready so the user can retry without re-navigating or losing the slot context. |

## Discrepancies / backlog

- ~~**No payment step.**~~ **RESOLVED (#2950/#2951, reconciled here by #2982.)** The page carries the pay-timing step and online prepay. The discrepancy stood for two releases after the feature shipped, and the spec still read "this page implements none of that" while the code did — a reminder that a spec nobody updates does not stay merely incomplete, it becomes actively wrong.
  - The flow offered is resolved by `BookingPaymentFlowResolver` from three inputs: the studio's payment-timing policy, whether the class is **priced**, and whether an online provider is **connected**. All three must hold for online payment to appear; any one failing collapses to pay-at-studio. That collapse is currently **silent to the studio owner** — tracked as #2981.
- **A Pending monobank attempt cannot be resumed** (#5047 follow-up, filed separately). `ResumeLiqPayCheckoutHandler` re-derives a resumed checkout from the payment row itself — safe for LiqPay because the payload it re-signs is stored on the row, but monobank's hosted `PageUrl` exists only in the `MonobankInvoiceCreated` event this repository does not replay, so there is nothing to hand back. The handler now recognises this (checks the attempt's own `Provider`) and returns "nothing to resume" rather than mis-resolving a LiqPay credential for a monobank row — which is what it did before #5047 and is the exact refusal this issue reports, reachable a second way. A student who opened a monobank checkout and left the page currently has no way back to it on this load path; giving each attempt a durable, resumable checkout (of any provider) is ADR-0017's target shape and is tracked there, not solved here.
- **An EXPIRED attempt is still unpayable** (#3637 follow-up). `PaymentExpiryWorker` flips a checkout still Pending after 24h to `Expired`. The resume above deliberately covers `Pending` only, so a student returning after a day gets no pay control — the seat stays held and the order stays owed, exactly as before. Resuming an expired one is safe on the money axis (same row, same order, and `Payment.IsSettleable` already admits `Expired`), but whether LiqPay still honours a hosted checkout for an order it saw a day ago is a provider question this repo cannot answer from source. Closing it properly means giving each attempt its own provider-facing reference — which ADR-0017 already declares as the target shape — so it is filed as **#3655** rather than guessed at here.
- **No cancel/trust-reflection hooks** — §8a states "from registration the student is a trust actor: the cancel sheet warns that cancelling without a reason may affect trust." This page has no cancel action at all (booking, once confirmed, offers no in-page way to cancel) and no post-act trust-reflection linkage.
- Confirm button is a plain `<button class="bk-confirm-btn">`, not the canon lit-key (`--take` text + underline + glow, no fill) — component-canon §3 violation shared with most of this facet's forms.
- Loading state is plain text, consistent gap across all public routes in this facet.
- The generic "Booking.Error.Generic" fallback for any unmapped domain-error key means a new invariant added to the Booking module (e.g. a future `booking.tenant_capacity_exceeded`) silently degrades to a generic message until this page's `switch` is updated — worth flagging to whoever owns the Booking module's error keys so this page's mapping gets revisited when new keys are added. **This has now happened once**: #3006 added `booking.instructor_cannot_book_own_class`, and the mapping was updated in the same change — a teacher shown "щось пішло не так" would read a deliberate refusal as a system fault and retry it. The prediction was right, so the note stays: the next key will land the same way unless whoever adds it reads this.
