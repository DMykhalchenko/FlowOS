# Storefront membership purchase (`/s/{Slug}/buy/{PlanId}`) — page spec

> **D33 (DEC-298, owner 2026-10-13):** what the membership applies to and what not, «Для кого», «Як оплатити» («На місці» only when the space accepts it), the refund rules of the space.

> **#13976 (DEC-456; board `BuyPlanAdConsent`):** to a visitor whom a Meta ad of this space brought, the consent line ends with the link «Приватність і реклама». It opens the window of the one switch; nobody else gets the link, and the page asks nothing. Who sees it: `docs/architecture/meta-conversions.md` §3.

| field | value |
|---|---|
| **Route** | `/s/{Slug}/buy/{PlanId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/MembershipPurchasePage.razor` over the shared parts of `src/Web/FlowOS.Web.UI/Components/Shared/` (`PurchaseShell`, `PlanOfferView`, `PlanPurchaseCard`; a gift: `PlanGiftOffer`, `PlanGiftState`); the app: `src/App/FlowOS.App/Components/Pages/PurchasePage.razor` (#14003, a gift #14033) — built by #3741. *(This cell carried a planned-route marker until the route existed. `PageSpecRouteGuardTests` treats such a marker as SELF-CLEARING and fails once the `@page` lands, so it has to be dropped in the same change that builds the page — left in place it would go on excusing a route it is supposed to police. Do not restate the marker's literal wording here, even to explain it: the guard's regex matches the phrase followed by an issue number wherever it appears in this cell, so a note ABOUT the marker re-arms the marker. That is not hypothetical — it failed exactly this way in #3741.)* |
| **Layout** | `ReadingLayout` (no site header, no footer) — the page draws the board's own top row «‹ Назад» + the wordmark (D52-S8a, #10084) |
| **Auth** | **mixed**, exactly as `../book/[SlotId]/spec.md` — `[AllowAnonymous]` on the attribute, with the page redirecting to `/account/sign-in?returnUrl=…` itself at the one branch that converts. Not `[Authorize]`: this app's default policy already demands an authenticated user, so `AuthorizeRouteView` would redirect an anonymous visitor **before this component's code runs**, and a plan that was withdrawn or never existed would send them to sign in to be told so (#3794 learned this live on the sibling route). |
| **Archetype** | Tenant-Mobile (conversion surface) — a **form/detail** surface under `component-canon.md` §4a, explicitly *not* a public feed (§6d names `BookingPage` and `ConversionFormPage` as this same case) |
| **Board** | `canvas/BuyPlan.html` — via [`board-index.md`](../../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | **built** — canon authored by #3730, page built by #3741 (under feature #3739). |

---

Trace ID: TRC-017 (Membership Purchase Lifecycle)
Related: TRC-UI-PUBLIC-PAGE-001, TRC-PATTERN-PAYMENT-001
Depends on: `page-canon.md` §6 (*The membership OFFER folds into the front door; only the PURCHASE gets a route*), §8/§8a, `../../spec.md` → *Абонементи*, `../book/[SlotId]/spec.md`
Issue: #3730 (this canon) · builds in #3739 · Epic #3934 · Feature #3642

---

## Purpose

The conversion point of the membership half of the storefront: a visitor reading the studio's front
door taps a plan in the **Абонементи** region, lands here, signs in if needed, pays, and walks away
with a membership that is bookable immediately.

**This route exists and `/s/{Slug}/memberships` does not** — the offer is a region on the front door,
the purchase is a route. That decision, and the evidence for it, is `page-canon.md` §6; it is the
graph's to make and this spec may not re-open it.

## Domain grounding (do not invent entities — verified against code 2026-08-12)

The entire chain behind this page is already **merged and DI-registered**. What is missing is this
page and the admin catalog (#3731) that authors the plans — not a backend.

- **The offer**: `MembershipPlan` (`Modules/Memberships/…/Aggregates/MembershipPlan.cs`) — `Name`,
  `VisitCount`, `IsUnlimited`, `ValidityDays`, `PriceKopecks`, `IsActive`. Read with the existing
  `GetMembershipPlansQuery(TenantId, ActiveOnly: true)`; **there is no
  `GetPublicMembershipPlansQuery`** despite #3739's acceptance criteria naming one, and none is needed
  — see `../../spec.md` → *Domain grounding*.
- **The attempt**: `MembershipPurchase` (#3732) — `Request(plan, clientId, now)` freezes a
  **snapshot** of the plan's terms (`PlanName`, `VisitCount`, `IsUnlimited`, `ValidityDays`,
  `PriceKopecks`) and never re-reads the live plan afterwards. Status is
  `Requested → Completed | Cancelled`, both terminal.
- **The command**: `RequestMembershipPurchaseCommand(TenantId, MembershipClientId ClientId,
  MembershipPlanId PlanId)`. **Two different refusals, not one**, and the page needs both — the
  commoner is the one easiest to miss: `RequestMembershipPurchaseHandler` throws
  **`membership.plan_not_found`** when the id resolves to nothing *for this tenant* (deleted plan,
  stale bookmark, another studio's id — deliberately indistinguishable from each other), while
  `MembershipPurchase.Request` throws **`membership.plan_not_available`** for a plan that exists and is
  inactive. Mapping only the second leaves the first surfacing raw on the likeliest path.
- **The state read**: `GetMembershipPurchaseStateQuery(TenantId, MembershipPurchaseId)` →
  **`MembershipPurchaseState?`**, a wrapper over `MembershipPurchaseDto(Id, Status, PlanName,
  VisitCount, IsUnlimited, ValidityDays, PriceKopecks, MembershipId?)`. Two things about its shape the
  page must not paper over: it returns **`null`** when the id does not resolve for this tenant (see
  *Returned*), and its `IsResolved` is derived — `Status != Requested` — so it answers "has this
  attempt finished", **not** "did it succeed". A page that reads `IsResolved` as success shows a
  cancelled purchase as a bought membership.
- **Money**: `OrderOnMembershipPurchaseRequestedHandler` provisions the Order **from the event
  snapshot** at request time (#3736 / ADR-0017), correlated by `MembershipPurchaseOrderId`. Checkout
  is the same `GenerateOnlineCheckoutCommand` the booking page uses — against whichever online
  provider the studio actually has Connected (#5047), never assumed to be LiqPay. Before #5047 this
  page called `GenerateLiqPayCheckoutCommand` unconditionally, so a studio connected only to monobank
  had a working "Придбати" button that refused every purchase with `payment.provider_not_connected`.
- **The grant**: `MembershipGrantOnSettlementHandler` (+ four provider subclasses) creates the
  `Membership` through the ordinary `Membership.Create` factory on settlement, idempotently. Its twin
  `MembershipPurchaseCancellationHandler` (+ five) cancels the purchase on a failed/expired payment,
  so no `Requested` row is left with no path forward. **The fifth subscriber is the one that closes the
  case the other four cannot see** (#3988): all of them key on a `Payment` row's transition, and a tap
  whose checkout is refused *before* any payment row exists — a studio with no usable connection — leaves
  nothing for a predicate over `Payment` to be true of. Measured live 2026-08-12: two taps, two `Requested`
  purchases, two live orders, **zero** payment rows, every outbox message handled without error. Nothing
  was broken; nothing was watching. `Order.LapseWithoutAttempt` now announces such an order after the same
  24h window a checkout gets, and `MembershipPurchaseOnOrderUnattemptedHandler` cancels the purchase and
  voids the order from it.
- **Identity**: the payer is resolved actor → the tenant's own CRM client (DEC-032), the same
  resolution the booking page performs — never the raw actor id, so one person is billed consistently
  across both flows (#3735).

### One asymmetry against booking, and everything on this page follows from it

**Booking is book-then-pay; purchase is pay-then-get.** A booking without payment is still a seat —
which is why `/s/{Slug}/book/{SlotId}` can state the booking flatly the moment the student returns
from the provider, and why an abandoned checkout there leaves something real to settle at the desk.

A membership without payment is **nothing**: `Membership` does not exist until
`MembershipGrantOnSettlementHandler` runs, and until then there is only a `Requested`
`MembershipPurchase`. So:

- **This page never states an outcome it has not read.** No state may infer "you have a membership"
  from a returning browser, a completed redirect, or the absence of an error.
- **There is no pay-later branch.** The booking page's `BookingPaymentFlowResolver` collapses to
  pay-at-studio when the studio has no connected provider; the equivalent here would be a promise to
  pay for a thing that does not exist yet — an off-system arrangement, which is the exact defect #3642
  was filed to end. When no usable provider is configured the page **refuses, in the app, in the
  reader's language** (below); it does not offer a handshake.
- **Every terminal state is reached by a payment event, not by this page.** The page requests and
  redirects; the outbox decides. Its job at the end is to report, accurately, what it can read.

## Component inventory

A **plan card** (`mp-plan-card`) — name · terms · price — rendered in every state, with an
`is-acquired` modifier for the settled state, mirroring `bk-slot-card`'s role on the sibling route.

- **Terms copy** is derived from the plan, not authored: «8 занять · діє 60 днів» /
  «Безліміт · діє 30 днів». `IsUnlimited` and `VisitCount` are one line, `ValidityDays` the other
  half of it.
- **Price** uses `PublicPriceDisplay.Format` — the one public-surface money format. There is no free
  branch: `MembershipPlan.Create` refuses a non-positive price (`membership.plan_price_invalid`), so
  «Безкоштовно» is a state the domain forbids and must not be ported from the class card.
- **After settlement the card states the terms it was BOUGHT on**, read from the purchase snapshot —
  never from the live plan. The studio may re-price between the tap and the callback, and only one of
  those numbers is a fact about this client (the same rule the booking page's receipt line follows).
- **The Ready state is the `BuyPlan` board** (#9312, layer 1 of the stack): eyebrow «<простір> · абонемент»,
  heading «N занять» (the plan name for an unlimited plan), one line «ціна · ціна за заняття · N днів від
  дня оплати» (the per-visit figure only when the price divides into whole kopecks per visit), «Для кого»
  — the signed-in account by name and masked phone with «Змінити» → `/me/account` — «Як оплатити» with the
  ways that exist, the consent line (`/terms`, `/refund-policy`) and the filled 56 px pill «Оплатити <сума>»
  (`--take-ink` fill; the board supersedes the §3 lit key on this surface). Later layers add the discipline
  chips and «Не діє на…» (the plan must first carry what it applies to) and «Діє на» (needs `PlanScope`, #7333).
  **«На місці» (#7542)** is the board's second way in «Як оплатити»: drawn only for a space whose prepay policy is not
  «card only» (`PaymentTimingPolicy` ≠ `Required` — the same policy that gives a class `BookingPayFlow.OnlineRequired`; read
  once in `GetPurchaseContextAsync` as `AcceptsOnSite`); card stays the default. Choosing it and tapping the key opens the
  purchase and its order **without a checkout** and reads «Оплата — на місці…» — the membership appears when the host records
  the cash (`RecordOfflinePaymentCommand` → `MembershipOnPaymentAcceptedHandler`), so the page claims no membership before
  that. The board draws no label for the key in this state; the page keeps «Оплатити <сума>». The board's «30 днів від першого
  заняття» is built for a plan that starts its term at the first visit (DEC-419, #10848): the price line says «30 днів від першого заняття» and the terms line adds «але не пізніше ніж через N дн. після купівлі»; a plan counted from the purchase keeps «від дня оплати». The purchase snapshot carries the same window, so a client sees what they agreed to.
  **The monthly online-payment limit (#12216 layer 2b, D52-X66b; behind `Release.Platform.ProLimits`).** When the space has
  used up the month's online payments and accepts «На місці», «Як оплатити» keeps one row, the board's single-way row, with
  «На місці» in it, and the key opens the purchase at the desk as above (`StorefrontPurchaseContext.OnlineLimitReached`). A
  space that takes only a card keeps «Карткою», and a gift keeps it too (a gift is paid only by card): that payer has no
  on-site way, so the payment goes through past the limit and is counted.
- **The frame is the board's (D52-S8a, owner 11.11, #10084):** column x = 24, 342 wide at 390; a top row `.mp-top` — «‹ Назад»
  (Golos 15/600, green) to `/s/{Slug}` on the left, the wordmark on the right; no public header, no breadcrumb, no footer;
  the policy line and the «Оплатити» key (`.mp-foot`) are the last block of a full-height frame and stand at its foot. The radio
  mark is the board's flat 22 px ring (2 px `--cta-fill` + a 10 px dot when chosen), not the washi embossed one; the consent line
  says «правилами повернення простору»; «Для кого» prints the last four digits of the phone in pairs, «••• 12 45».
- **Back-link to `/s/{Slug}`** in every state — the discovery-graph edge this route owes its visitor
  (`page-canon.md` §6). It is the studio's **name**, never the slug.

## Behaviour — state machine (`PurchaseState`: Loading → NotFound | Withdrawn | GateClosed | Ready → PayRedirect → Returned)

1. **Loading** — the plan fetch is in flight.
2. **NotFound** — the plan does not resolve for this slug's tenant (bad id, another studio's plan,
   deleted). One message, a back-link, no retry — and deliberately the **same** message for all three,
   because distinguishing them would answer "does this studio have a plan with this id" for anyone who
   asks. A cross-tenant `PlanId` is already indistinguishable from a missing one at the command layer
   (`RequestMembershipPurchaseCommand`); the page keeps that property rather than undoing it.
3. **Withdrawn** — the plan resolves but `IsActive` is false. This one **does** get its own message
   («Цей абонемент більше не продається») plus the back-link, carved out of NotFound for the same
   reason #3794 carved `AlreadyStarted` out of it on the booking route: it is the refusal a real
   visitor actually walks into — a link shared in a DM, or a bookmark that outlived a price change —
   and it leaks nothing, since they are being told about a plan they were already looking at. Naming
   *this* one and no others is the point; a wall of refusal copy is what #3745 chose not to build.
4. **GateClosed** — `Tenant.BookingOpensAtUtc` is in the future. States the opening date
   («Простір відкривається <дата>») and offers the back-link, no key. **The reason is not symmetry
   with the schedule**: a membership's validity window is anchored to the day the client **paid**
   (`MembershipGrantOnSettlementHandler` → **`MembershipPurchase.ValidityWindowFrom`**, off the frozen
   snapshot — `MembershipPlan` carries an identically-named method that this path never calls, and
   citing that one would contradict the snapshot rule stated above), so a 30-day pass sold
   two weeks before the space opens is a 16-day pass and nobody told the buyer. The server must refuse
   here regardless of what any page shows — a stale front door, a shared link and a cached page all
   reach this route directly, which is the same posture `PublicScheduleClient.GetSlotDetailAsync`
   already takes for a gated booking.
5. **Ready** — plan card + one key. Reaching Ready is what requires sign-in: the checks above run
   **first**, so a visitor who was never going to buy anything is never sent to sign in. On the way in
   it may also render one quiet line and never a block:
   - **«У вас вже є активний абонемент до <дата>»** when the client already holds one at this studio.
     **Stacking is allowed by owner ruling** (#3732) and this line must not become a refusal, a
     confirm dialog, or a disabled key — it exists because the one failure mode worth spending a line
     on is a client buying a second pass they did not mean to, and that is information, not a decision
     the product gets to make for them.
     > **Query with the tenant's CRM `ClientId`, never the ASP.NET user id.** Every `Membership` is
     > stored against the CRM `ClientId`; `Client.CreateLinked` mints a fresh `ClientId.New()`, so the two
     > are never equal (#3961). This page resolves the CRM client anyway (it must, to place the purchase).
     > The cross-tenant `IStudentMembershipClient` that once looked like a source was deleted (#8682).

   On tap: resolve the actor → CRM client (DEC-032), call `RequestMembershipPurchaseCommand`, then
   generate the checkout and enter **PayRedirect**. A domain `InvalidOperationException` maps by
   message key to an inline error box and the page **stays on Ready** so the client can retry without
   re-navigating. Keys this page owns: **`membership.plan_not_found`** and
   **`membership.plan_not_available`** (both — see *Domain grounding*), plus the payment-refusal tier
   below. #3741's translations need both.
6. **PayRedirect** — a scriptless affordance to the provider's hosted checkout: a native form POST for
   LiqPay, a plain link to the hosted invoice for monobank (#5047 — which provider is resolved
   server-side, not assumed). Scriptless by construction either way, so the CSP stays at
   `script-src 'self'` and no third-party origin is admitted — the same mechanism as #2950/#2951, not a
   second one.
7. **PayRedirect is also a LOAD state (#3637's lesson, and #3739 asks for it by name).** On load, a
   client whose `MembershipPurchase` for this plan is still `Requested` with money owed on its order
   re-enters PayRedirect with a **working** checkout, instead of being shown the buy key again.
   - **It resumes; it never re-charges.** The checkout handed back is the same attempt, re-derived
     from the order already correlated by `MembershipPurchaseOrderId`. This is a constraint, not an
     optimisation: an order's provider-facing reference is unique per tenant (ADR-0017), so opening a
     *fresh* checkout is either refused (`payment.order_id_exists`) or, with that guard relaxed, a
     double-charge generator wearing a bug fix.
   - **Here the stakes are higher than on the booking route, and the shape of the bug is inverted.**
     There, losing the pay form left a **held seat** the studio could settle in person; here it leaves
     a `Requested` purchase, no membership, and — until `PaymentExpiryWorker` flips the attempt and
     `MembershipPurchaseOnPaymentExpiredHandler` cancels it — a client who believes they are buying
     something. A reload, a back-navigation, a dropped circuit or a phone call mid-checkout must not
     be able to produce that.
   - **A purchase that is already `Completed` does not divert here** — it falls through to the
     acquired reading of Returned, because there is nothing left to pay.
8. **Returned** — where the provider's `ReturnUrl` lands. **The redirect and the settlement are
   independent**: the client's own browser brings them back while the callback settles server-side,
   possibly later, possibly failing. Unlike the booking route there is **no certain half to state**,
   so this state reports exactly what `GetMembershipPurchaseStateQuery` says and nothing more:

   | `MembershipPurchase.Status` | Reading |
   |---|---|
   | `Completed` | «Абонемент активний» + the card in `is-acquired` with the terms **from the snapshot**, and the one next move: `/s/{Slug}/classes`, because a pass the client cannot immediately spend is a receipt, not a product. |
   | `Requested` | Honest in-flight copy — the payment is still settling. Not an error, not a success, and **not a spinner that implies it will resolve on this screen**: settlement is an outbox event, and the client may close the tab. Says where they will see it (their own memberships) rather than asking them to wait — **which is a promise #3961 currently breaks**, since that list is queried by a different id than memberships are stored under and comes back empty. **#3961 ships first; the copy is not to be hedged** (Yoda, 2026-08-12). An earlier draft of this row offered the alternative of naming the studio instead — that was wrong: rewording the sentence hides the same defect under another word, and «успішна покупка, що виглядає невдалою» is the most expensive text this page could carry. Epic #3934 cannot be counted closed without a **live** confirmation of #3961. |
   | `Cancelled` | The payment failed or expired; nothing was granted and nothing is owed. Offers the buy key again — a fresh attempt is a new purchase, which the domain permits and which is the whole recovery. |
   | **`null`** (the read did not resolve) | Falls through to **Ready**, with no claim made either way. This row exists because the query is nullable and the three statuses above do not cover it: a mistyped or stale id, another tenant's purchase, or a `booked=`-style pairing that failed the ownership check all arrive here, and every one of them is answered correctly by "here is the plan, buy it if you want". Silence is the only honest reading — the page cannot distinguish "no such purchase" from "not yours", and must not try. |

   - **The purchase id in the return URL is an input, not a credential** — the same rule the booking
     route learned. Admit it only after checking both that the signed-in client **owns** that purchase
     and that it is **for this plan**. Ownership alone is not enough: pairing one's own cheap purchase
     with an expensive plan's route would render that plan's name and price above an "active" line — a
     screenshot that reads as a receipt for something nobody bought. Nothing server-side is corrupted,
     which is exactly why it would go unnoticed; the damage lands on whoever reads the screen at the
     desk. Either check failing falls through to **Ready**.

### Payment refusals — three tiers, inherited not reinvented (#3881)

The studio may have no usable payment connection, and this page must say so **itself**. The mapping is
the booking route's, and it is inherited deliberately so the two cannot drift: `payment.provider_not_connected`
and `payment.liqpay_public_key_missing` share one message (to a client, a missing credential and an
incomplete one are the same event); `payment.liqpay_demo_credential` gets its own, because a seeded
demo tenant is publicly listable like any real studio and "try again later" would invite a wait for
something that will never happen.

**The front door does not pre-hide the key for this.** The Абонементи region shows «Придбати»
regardless of the studio's provider state, and the refusal happens here — the same posture the booking
page takes on instructor-self-booking: ask the domain, let it refuse, and the rule holds on every entry
point rather than living in one screen. Pre-hiding would also cost the front door a payment-config read
it does not otherwise need.

## «У подарунок» — a plan sold as a gift (D52-X39, DEC-426, #11551)

Boards: `BuyPlanGift`, `BuyPlanGiftErrors`, `BuyPlanGiftResume`, `BuyPlanGiftUnlim`, `BuyPlanGiftClosed`, `BuyPlanGiftSignedIn`, `GiftPaying`, `GiftPayCancelled`, `GiftBought` (1440: `DeskBuyPlanGift`, `DeskGiftBought` — the same page in a 560 px column).

- **The choice.** `Release.Memberships.Gift` on and a plan with «Подарунок дійсний, місяців» → tabs «Собі · У подарунок». `?gift=1` opens the second. The flag off hides only the sale: a gift already paid for is still shown.
- **The form.** «Кому» (required, 100) and «Побажання» (200), the line «Подарунок дійсний до … Строк абонемента почнеться, коли … його активує», «Карткою зараз» only, no «Для кого». The price line never says «від дня оплати»: a gift's term starts at activation. Errors stand under their fields, with the form summary from two (D45-V3).
- **Sign-in.** An anonymous visitor on `?gift=1` fills the form; the pay key keeps the words in the tab (`IDraftStore`, no actor), signs in and returns to `?gift=1` with them and «Ви увійшли — імʼя й побажання збережено». The words never travel in the address. Choosing «Собі» anonymously goes to sign-in, as the plain address does.
- **Closed booking.** The form is drawn, the reason above it, the key off.
- **Their own purchase and the gift they began are read apart** (#14120): the newest of one never hides the other. With both unpaid, «Собі» continues their own first and «?gift=1» continues the gift; switching to «Собі» continues their own unpaid purchase instead of offering the plan again.
- **An unfinished payment of a gift** is the newest gift of this buyer at this plan: it opens on the gift with its words read-only, the banner and «Продовжити оплату». It is never resumed as a membership for the buyer. A monobank attempt is continued on the bank's own page it was given, as on «Собі» (#14003); one that is alive at the bank but left no page says «payment.checkout_still_open».
- **`?purchase=<id>` of the buyer's own gift** (any of their gifts, not only the newest; read before the sale's refusals): `Requested` → «Оплата обробляється» (no link, no QR); `Cancelled` → «Оплату скасовано», «Спробувати ще раз» with the same words; `Completed` and still activatable → «Подарунок готовий»: the card, the QR, «Скопіювати посилання», «Поділитися посиланням». The 22-character code is never written out. Anyone else's id, or a gift already activated, returned or past its date, makes no claim (no board draws that reading for a buyer).
- **The notice «Оплата обробляється» promises** (D52-X39g): when the gift is issued — any payment confirmation — the buyer reads «Подарунок готовий · Кому: {name on the gift} · {plan} · {space}» in «Події» («Інфо», in the app only; `MembershipGiftIssuedNotificationHandler`). It carries no code; its tap opens «Мої оплати», where the link is.
- **In the app** (#14033) the same form and the same states, in the signed-in person's own screen: the card is taken on this page, opened over the app, and on the return the app reads paying, not paid or ready from the server.
- **The receipt text** sent to the provider: «Передплата за послуги: абонемент <план> (подарунок)» (D52-X39d).

## «Від простору» — the plan's own terms (board `BuyPlanTerms`, #10850, owner 2026-11-18: the text is PER PLAN; behind `Release.Memberships.PlanTerms`)

Between the payer row and «Як оплатити» (so before the consent line), in the plan flow and in the gift flow: the section label «Від простору» and one bullet per line of `MembershipPlanDto.TermsText` (blank lines dropped, each line trimmed), written as text, never as markup. Nothing is drawn for a plan with no text or while the flag is off. The text shown is the plan's live text; the purchase copies it at request time (`MembershipPurchase.TermsText`), so a later edit never changes what a buyer agreed to. Not built here: the rows of the section «Умови користування» the board draws above it (Діє на, Занять, Строк, Пауза, Пізнє скасування) — they are a separate piece of work and the board's 19.11 edit.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| **initial loading** | A real skeleton matching the plan card's dimensions — **not** the plain "Loading…" text the booking route still carries (its own Discrepancies flag it as a facet-wide gap). A new surface does not inherit a known defect. |
| **unauthorized (401)** | In-component redirect to `/account/sign-in?returnUrl=…` at the Ready branch only, mirroring `RedirectToSignIn.razor`'s pattern rather than inventing a second one (#3794). |
| **forbidden (403)** | N/A — there is no permission to lack; every refusal here is a state of the plan, the tenant or the payment connection. |
| **tenant missing / suspended** | The public 404 `PublicSurfaceExistenceMiddleware` already answers before this page is reached — same mechanism, same one-message posture as `/s/{Slug}` (`../../spec.md` → *Required states*). |
| **empty data** | N/A — a route addressed by `PlanId` either resolves one plan or is NotFound; there is no list to be empty. |
| **validation failure** | N/A — no fields. The one input is the route's own `PlanId`. |
| **mutation pending** | The key disables and swaps its label; no double-submit. A second tap must not be able to raise a second `MembershipPurchase`, because a second purchase is a second order and a second charge. |
| **mutation success** | PayRedirect (the client leaves) or, on resume, the Returned reading. There is no in-page "done" that precedes settlement. |
| **mutation failure** | Inline error box mapped by message key; state stays Ready. |
| **partial failure** | The active-membership line is the one non-essential read; if it fails the page renders **without it** rather than blocking the purchase — an informational line is not worth a refusal. |

## Test plan (Component; no `RequiresContainer`)

- Each state renders from a faked plan/purchase client: Loading skeleton, NotFound, Withdrawn, GateClosed, Ready, PayRedirect, and all three Returned readings.
- **Withdrawn is its own message, and NotFound is one message for all three of its causes** — assert the cross-tenant plan and the missing plan render *identically*.
- Ready requires sign-in: an anonymous visitor on a live plan redirects with a `returnUrl` naming this exact route; an anonymous visitor on a *withdrawn* plan is **not** redirected and reads the refusal (the #3794 ordering, which is the whole reason the attribute is `[AllowAnonymous]`).
- **Resume-on-reload**: a `Requested` purchase with an owed order loads straight into PayRedirect with a checkout, and a **`Completed`** one does not divert. Assert the resumed checkout carries the **same** order reference — a test that only asserts "a form rendered" passes for the double-charge bug.

  > **Do not write a second test template for this, and probably do not write a second handler either**
  > (Yoda, 2026-08-12: mirror the type of test that already guards this state machine on `BookingPage`
  > rather than inventing one). That guard is `ResumeLiqPayCheckoutHandlerTests` — **unit** tests on the
  > handler, not component tests — and it already carries the non-vacuity control this page needs
  > (`TheEqualityAboveIsNotVacuous_ADifferentChargeProducesADifferentPayload`), plus the
  > settled-order, expired-attempt and placeholder-credential branches.
  >
  > **And the handler itself looks reusable as-is:** `ResumeLiqPayCheckoutQuery(TenantId, string
  > OrderId, …)` resolves the order with `FindBySubjectRefAsync` — it is **subject-ref opaque**, the
  > same property that let `OrderOnMembershipPurchaseRequestedHandler` reuse the generic Order in
  > #3735. A membership purchase's subject ref is `MembershipPurchaseOrderId`, so resume plausibly
  > costs a *call*, not a mechanism. Verify that before building anything — the claim here is that the
  > query does not care what the subject is, which is measured; that nothing else in the path does is
  > not.
  >
  > What remains genuinely this page's to test is therefore narrower than it looks: **the routing into
  > resume** (which state the page enters, given a purchase status and an owed order), at the component
  > level. The resume itself is already covered one layer down.
- The active-membership line renders as information and **does not** disable the key (stacking is allowed, #3732) — with a control case asserting the key is live in exactly that state.
- Returned admits the purchase id only when it is both owned and for this plan; the mismatched pairing falls through to Ready.
- GateClosed: no key in any branch, the date renders; control case — a tenant with no gate reaches Ready normally.
- Payment refusals: all three tiers map to their own copy, with `provider_not_connected` and `liqpay_public_key_missing` asserted to share one.

**No `RequiresE2E` purchase smoke** — #3739's acceptance criteria ask for one; it is not worth writing
as a gate (Yoda, 2026-08-12). `docs/process/quality-gates.md` excludes `RequiresE2E` from **every**
local and CI gate; it is observed only by a scheduled staging run reported to the chat, so such a test
blocks nothing and its absence breaks nothing. The component + unit pair above is the real net. The
live pass over the built surface happens after deploy, by hand, as it does for every other payment
change.
- Purchase-time terms are read from the **snapshot**: a plan re-priced after `Request` renders the bought price, not the current one.

## Discrepancies / backlog

- **Built by #3741.** This spec is the artefact it was built against, and the mockup beside it is the visual half. The three corrections that pass found in this spec are recorded below rather than silently diverged from.
- **The mockup's `.success-check` and `.flow-link` use `--take` and `--wave` as TEXT colours, which the repo's own AA guard rejects** (`InkContrastGuardTests.NonTextInkTokens_AreNotUsedAsTextColour`, #3571 — both are fill/border/glow tones). The built page uses `--take-ink` and `--wave-ink`; the mockup still carries the failing pair. It is the same class of defect the mockup's own comment congratulates itself on catching for `.mp-buy`'s glyphs — caught there, missed two rules below. **Fix the mockup when it is next touched**; the colours are visually indistinguishable, so nothing about the design changes.
- **The `tenant missing / suspended` row above is WRONG for this route, and was corrected in code.** `PublicSurfaceExistenceMiddleware` does not police it: its 404 regexes match only `/s/{slug}` and `/s/{slug}/classes`, and its own comment records that the conversion routes — `/s/{slug}/book/{slotId}` explicitly, and now this one — are "answered by Blazor rather than by the 404 below" (the wider `TenantScopedRoute` regex beside it serves the renamed-slug 301, not the 404). So an unresolvable or suspended slug arrives at the component, and the page answers it with **NotFound**, the same one message a missing plan gets — which is also the one-message posture the row was reaching for. The row is left in place, corrected here rather than deleted, because "the middleware already handles it" is the assumption that would be made again. A space withheld by DEC-401 gets the same NotFound from everybody but the review account it belongs to, on this page and in its first-party API (#14011).
- **A `Completed` purchase on a COLD load falls through to Ready, not to the acquired reading** (owner ruling, 2026-08-12). §7's "does not divert here" is scoped to the resume check — a settled order owes nothing, so resuming it would attempt a second checkout. Applying it to every load would render «Абонемент активний» with no key for anyone returning to a plan they once bought, forbidding the second purchase that #3732's stacking ruling exists to allow, and leaving the Ready stacking line unreachable for the same plan. The acquired reading is therefore reached only via the return URL's `purchase=` id, owned and plan-matched.
- **`GetLatestMembershipPurchaseForPlanQuery` was added by #3741, and the issue's stated Command/Query Scope ("existing, unchanged") was incomplete.** Resume-on-reload needs to find the client's open attempt on a load that carries no purchase id, and `IMembershipPurchaseRepository` had only `FindAsync(id)`. Without it the resume half of this spec is unimplementable, not merely unimplemented.
- **Two architecture guards demanded entries the day the Razor file landed, and neither failed before then** — both are driven by the routes actually on disk, not by the canon tables, which is why #3730 could add the table rows without turning CI red. #3741 added `MembershipPurchasePage.razor` to `StorefrontDiscoveryGraphCoverageTests.EdgesOwed` (with the rendered-link assertion for the `/s/{Slug}` back-edge) and its route to `SitemapCoverageTests.Excluded`, plus the `Disallow: /s/*/buy/` line page-canon §6 instructs. A third guard was NOT anticipated here and cost a CI round: `PageSpecRouteGuardTests` treats the planned-route marker as self-clearing, so the **Page file** cell above had to change in the same commit — see the warning in that cell about restating its wording.
- **`RequestMembershipPurchaseHandler` and `GetMembershipPurchaseStateQueryHandler` were unregistered in DI until #3741**, listed as known orphans since #3734/#3733. Component tests inject substitutes, so nothing was red while the container could not build either handler — the trap `MembershipsInfrastructureExtensions`' own #3738 comment records happening once already on this very chain.
- **An expired attempt is unpayable, and here that is louder than on the booking route.** `PaymentExpiryWorker` flips a checkout still Pending after 24h to `Expired`, at which point `MembershipPurchaseOnPaymentExpiredHandler` cancels the purchase — so the client's recovery is to buy again, which this page supports. **The same worker sweeps the attempt that never began** (#3988): a refusal on this page leaves the purchase `Requested` with the buy key live, and until that sweep runs, a client who taps twice has two `Requested` purchases and two live orders. The page is correct throughout — it shows the mapped refusal and a reload does not strand — so this is residue, not a visible defect, and it is reaped rather than ratified. The underlying "one attempt, one provider reference" gap is #3655 (ADR-0017's target shape); nothing here works around it.
- **A purchase can be `Cancelled` with money landing afterwards, and nothing refunds it automatically** — `MembershipGrantOnSettlementHandler` logs a warning naming exactly that (`no membership granted and NO refund is recorded automatically`). This page cannot see that state (it reads `Cancelled` and offers a fresh purchase), so a client in it has paid for nothing until a human acts. Consolidating the refund codes across this path is #3824; the surfacing of it to the **host** belongs to #3742's admin visibility, not here.
- **#3961 — a client cannot see any membership they hold**, because the student profile reads them by a
  different id than every write path uses. Filed from this pass. It is not this page's bug, but it is
  this epic's acceptance criterion («the host sees the purchase … » has a client-side twin that nobody
  wrote down): a purchase that completes correctly and is invisible to the buyer will be read as a
  failed purchase, and this page's Returned state points the client at exactly that empty list.
- **No admin surface authors plans yet** (#3731), so on any current database this route resolves nothing — including staging. Whoever builds #3739 must not read an empty storefront as a defect in their own work.
- **The trust/reflection linkage §8a describes for registration has no equivalent here, deliberately.** Buying a pass is a commercial act, not attendance; trust moves on the closing form after a class, and hanging it off a purchase would let money buy a trust signal. Recorded so the omission reads as a decision.
