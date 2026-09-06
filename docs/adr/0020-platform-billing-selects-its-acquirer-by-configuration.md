# ADR-0020: Platform Billing Selects Its Acquirer by Configuration

Trace ID: TRC-ADR-0020
Status: Accepted (#5031), amended by #5162 — see *Amendment: what the second acquirer cost*
Related: DEC-067 (FlowOS owns the charge schedule, never `action:subscribe`), DEC-093 (price is
per-`BillingPeriod`), ADR-0009 (Ukrainian bank integration), ADR-0019 (a payment connection belongs to a
subject) — the client→studio Payments context, which this ADR does **not** touch

## Context

Platform billing — the money FlowOS collects from studios and practitioners for their own subscription —
resolved exactly one `IBillingProvider`: `LiqPayBillingProvider`, registered directly in
`PlatformInfrastructureExtensions`. Two sibling seams were registered the same way, both LiqPay classes:
`IBillingSignatureVerifier` (the callback's only authentication) and `IBillingHttpTransport` (the outbound
POST of a server-side renewal charge).

So every path that charges a tenant — `StartSubscriptionPurchaseCommand`,
`InitiateSubscriptionChargeCommand`, `ResolveStuckChargeCommand` — went through one acquirer, and there was
no code path that could take a second one.

On **2026-09-03** that stopped being hypothetical: the LiqPay merchant was refused activation and the store
was blocked, the refusal stated as final. The channel is recoverable — a new store can be registered, and
the site now meets eight of the nine published merchant requirements — but the episode showed both halves of
the risk: the dependency is real, **and an approved second acquirer would not have restored billing**,
because the composition root named one implementation.

## Decision

**The acquirer is selected by configuration — `PlatformBilling:Provider` — and an unrecognised name refuses
to boot.** `liqpay` is the default; `monobank` was registered by #5162 and is what platform billing actually
runs through after the owner's 2026-09-05 ruling. LiqPay's behaviour is unchanged.

Three rules carry the decision:

1. **An acquirer is the whole set of seams, not just the request signer.** `IBillingProvider`,
   `IBillingSignatureVerifier`, `IBillingHttpTransport` and — since #5041 — `IBillingCallbackTranslator` are
   registered together, in one branch of
   `PlatformBillingProviderServiceCollectionExtensions.AddPlatformBillingProvider`. A half-swapped set —
   signing with acquirer A, validating acquirer B's callbacks — fails as an unexplained rejection of every
   real payment rather than as a refusal to boot.
2. **A name nobody registered throws `platform.billing.provider_not_supported` at startup.** It must not
   fall back to the default: falling back bills through LiqPay on a stand whose operator and whose runbook
   both say otherwise, and the only symptom is money arriving in the wrong merchant account, discovered at
   reconciliation. Empty or absent means "not configured" — the default — because that is what
   `.env.example` ships.
3. **Adding an acquirer touches no command.** It is four classes plus one `case` (three when this ADR was
   accepted; #5041 added the callback translator, which is what made the claim true of the reconcile
   handler too). The commands, the `Subscription` aggregate and the reconcile handler depend on the ports
   only, and continue to. **The second acquirer held this rule and broke the count** — no command changed,
   and three things outside the commands did; see the amendment below.

`PlatformBillingProviderSelectionTests` pins all four, including the refusal — if that test ever passes by
resolving LiqPay, the selection has become decoration.

## What a second acquirer must implement

**`IBillingProvider`** — builds a signed request; it never executes one.

| Method | What the acquirer must support |
|---|---|
| `CreateHostedCaptureAsync` (was `BuildHostedCaptureRequest` until #5162) | A hosted (browser) flow that both charges and returns a **reusable off-session token** for later renewals. FlowOS drives the renewal schedule itself, so a provider-managed subscription/recurring product is **not** an acceptable substitute (DEC-067). |
| `BuildTokenChargeRequest` | A server-side off-session charge against that stored token, with no browser present. |
| `BuildStatusRequest` | A **read-only** re-query, which can never move money — this is how a charge whose callback was lost is settled instead of re-charged (#3216). Takes a `BillingStatusQuery` (OUR order id **and** an optional acquirer-own reference), not a bare order id — added by #5192 because an acquirer that looks an order up only by ITS OWN id (Monobank's invoiceId, never our merchant reference) cannot be adopted on the bare-order-id shape at all. Monobank's `BuildStatusRequest` still throws `platform.billing.status_query_not_supported`, now narrowed to exactly the row where no acquirer reference was ever recorded (a charge armed before #5192 shipped, or one whose response disclosed none) — `Subscription.RecordAcquirerReference` persists it, as a second write after `BeginCharge`, once the acquirer's own response is in hand. `IBillingProvider.ExtractAcquirerReference` reads that reference out of a provider's synchronous response body; LiqPay's implementation returns `null` (it needs no such id) and is the acceptable answer for an acquirer with nothing to disclose. |

**`IBillingSignatureVerifier`** — verifies the callback over the raw payload, before anything is decoded.
An acquirer whose webhook carries no verifiable signature (or a bearer/IP-allowlist scheme instead) needs
this port satisfied some other way; the reconcile handler will not mutate a row without it.

**`IBillingHttpTransport`** — posts the signed request and reports **`Delivered` vs `TransportError` only**.
A transport error is *not* a charge failure: the money may well have moved, so the charge stays in flight
and dunning must not start. The synchronous response body is for logging and must never drive a transition.

**`IBillingCallbackTranslator`** (#5041) — reads the acquirer's own callback and its status-query response,
and returns a `BillingCallbackResult`: the order id verbatim, the raw status word (carried opaquely as the
second half of the idempotency key), a `Success`/`Failure`/`Pending` outcome, and — when the callback is a
capture — the card token, the brand, and the **tail the acquirer discloses, already extracted from its own
mask format**. Two digits for LiqPay (`sender_card_mask2` discloses no more), four for an acquirer that
discloses four; the reconcile core stores what it is given and never re-derives it, because a shortening
rule belonging to one acquirer would silently truncate the next one's tail into a number no cardholder
recognizes. The adapter also declares which `BillingProvider` a card captured through it belongs to.

Everything acquirer-shaped about a callback lives here — payload encoding, field names, status vocabulary,
mask format, and whether a sandbox/test status counts as a paid success (the platform supplies the policy as
`BillingReconcileOptions`; the acquirer supplies the word). A status the adapter does not recognize must
come back `Pending`, never `Failure`: pending is neither applied nor deduped, so the eventual terminal
notification still lands. The order id is the one field with no safe fallback — a callback without one 500s
the webhook into the acquirer's retry loop, so an acquirer that can post one must have that closed before
adoption.

## What the callback surface must look like

The webhook is `POST /platform/billing/callback` (`PlatformBillingEndpoints`), unauthenticated, its URL
deployed per stand as `PlatformBilling:ServerCallbackUrl`. `ReconcileBillingWebhookHandler` is the only
thing that turns a callback into a subscription transition, and it requires four properties of whatever an
acquirer's adapter feeds it:

- **The order id comes back verbatim.** FlowOS encodes the subject in it (`BillingOrderReference`); an
  acquirer that rewrites or truncates order ids cannot be reconciled.
- **A terminal outcome distinguishable from a non-terminal one.** Anything not recognised as terminal is
  treated as pending: neither acted on nor deduped, so the eventual terminal notification still lands.
- **`(order_id, status)` is the idempotency key**, backed by a unique index — a replay is a no-op, and a
  late original callback and a status re-query for the same charge apply exactly once between them.
- **The card token, mask and brand ride the capture callback**, which is what makes a card-on-file storable
  — and on the Capture branch this is now an enforced requirement, not a description: a capture callback
  reporting `Success` with no card token throws `platform.billing.capture_token_missing` rather than
  activating the subscription (#5204). The plans page promises automatic renewal before the buyer clicks
  (#4506); an acquirer that cannot reliably return a reusable token on every capture must not be offered on
  this path. Not hypothetical — Monobank's TEST-token path is explicitly undocumented on whether it returns
  one at all.

## Amendment: what the second acquirer cost (#5162)

Monobank was adopted on 2026-09-05. It held rule 3's substance — **no command, no aggregate and no reconcile
logic changed** — and falsified its arithmetic. The count was measured against an acquirer shaped like
LiqPay, and the shape is what did not survive.

Three things outside the four classes had to move, and each was invisible from the ADR's own vantage point:

1. **The hosted-capture seam was synchronous and returned a signed blob.** LiqPay signs a payload locally
   and the browser POSTs it to a fixed checkout URL; Monobank has no such URL — its API mints one invoice
   page per purchase and answers with that page's address, over the network. `BuildHostedCaptureRequest`
   became `CreateHostedCaptureAsync`, returning a `HostedCheckout` (a destination plus the fields, if any,
   to carry there). "Form or redirect" is the difference, and no signature could express both.
2. **The signature-verification seam was synchronous for the same reason.** LiqPay verifies with a shared
   secret already in options — a pure computation. Monobank verifies with the ACQUIRER'S public key, fetched
   over HTTP, cached, and re-fetched when a signature stops validating, because the provider rotates it and
   instructs callers to re-request. A synchronous seam leaves only blocking on that I/O inside a request
   path, trading a rejected forgery for a starved thread pool. `Verify` became `VerifyAsync`.
3. **The acquirer was named in the UI, where no seam could reach it.** `PlanComparisonPage.razor` carried
   `action="https://www.liqpay.ua/api/3/checkout"` in its markup. So this ADR's central claim — the acquirer
   is a configuration change — was **formally true and practically false**: the selection switched, and the
   buyer's browser was still sent to LiqPay, with nothing reporting it. This is the failure the ADR is most
   worth remembering for. A seam is only as wide as its furthest caller, and the furthest caller was a
   string in a template.

And a fourth, at the door rather than in the seams: **the callback carries its signature differently per
acquirer** — LiqPay as a form field, Monobank in an `X-Sign` header over the raw body. `PlatformBillingEndpoints`
reads both rather than gaining a fifth port; a third shape needs a change in that method, which is stated
there so the next author does not find it out by having their callbacks rejected.

**What this does NOT change:** rules 1 and 2 held exactly as written, and rule 3's promise about the domain
held. The lesson is not that the seams were wrong — it is that *"four classes and one case"* described one
acquirer's shape and was read as a general law. The honest form of rule 3 is **"no command, no aggregate, no
reconcile logic"**, which is a claim about the domain and is testable; the class count is not.

## Consequences

- The single point of failure is now a one-line configuration change plus an adapter, instead of a change to
  the composition root and every registration around it.
- **The callback vocabulary was still LiqPay's when this ADR was accepted, and no longer is** —
  `ReconcileBillingWebhookHandler` decoded base64 JSON with LiqPay field names (`order_id`, `status`,
  `token`, `sender_card_mask2`, `sender_card_type`) and classified against LiqPay status words (`success`,
  `sandbox`, `failure`, `error`), so a second acquirer had to reshape its callback into LiqPay's before it
  could be reconciled. **#5041 closed that**: the decode and the classification moved behind
  `IBillingCallbackTranslator` (`LiqPayBillingCallbackTranslator` for LiqPay), and the reconcile core now
  works on a provider-agnostic `BillingCallbackResult`. `ResolveStuckChargeHandler`'s status-response
  parsing moved with it. The residual named here is therefore closed, not outstanding.
- `PlatformBillingOptions` keeps its LiqPay-named keys (`LiqPayPublicKey`/`LiqPayPrivateKey`) — they are
  deployed secrets in every stand's compose and SOPS store, and renaming them is a deployment change, not a
  code one. A second acquirer adds its own keys alongside.
- **This ADR is a claim about a DEPLOYED stand, and the code is only half of it.** The selection reads
  `PlatformBilling:Provider`, which reaches a container only if the compose forwards it AND the stand's
  secrets store declares it. Both halves have failed silently, in the same direction, with the same
  symptom — the key binds empty, the fail-fast never fires, and billing continues through the default:
  - the composes forwarded four `PlatformBilling__` variables and not this one (flowos-ops#1123's shape
    again — tracked and fixed as flowos-ops#1658, documented in #5193);
  - and forwarding is necessary, not sufficient: a forwarded key that no store declares still arrives as
    an empty string (flowos-ops#1806, which found `PlatformBilling__Provider` among 42 such variables on
    staging, with the prod count NOT measured rather than zero).

  **While LiqPay was both the default and the only registered name, neither gap cost anything.** Since
  #5162 they are the whole deployment: a stand configured for `monobank` still bills through the blocked
  LiqPay merchant, and the symptom is a failing checkout rather than anything naming the variable. So
  before trusting this ADR on any stand, verify the value **arrived in the container** — not that it is in
  a `.env`. That is a different measurement, and no test in either repository can make it for you.
- **The landing footer's acquirer mark does not read the setting** — it is literal markup in `Home.razor`
  (#5021, a LiqPay merchant requirement), so a second acquirer is five changes, not four. #5162 fixed the
  same defect on the PLANS page, where it decided where the buyer's browser went; the footer's copy is a
  claim to the reader rather than a destination, so it is left as a separate correction — **tracked as
  #5194**, because a correction named only in prose is one nobody is accountable for. What the footer should
  say once the acquirer is Monobank is the owner's and legal's call, not a code change: the mark was added
  to satisfy a LiqPay merchant requirement (#5021), so removing it and replacing it carry different
  obligations.
- One callback route is shared by all acquirers. Since only the selected one is registered, there is no
  ambiguity about which verifier a payload is checked against.
- **Not decided here:** runtime failover between two live acquirers, or per-subject routing. The selection
  is per stand and read once at startup, which is what an acquirer outage of the 2026-09-03 kind needs (a
  configuration change and a restart), and it is deliberately less than a dual-rail billing system.
