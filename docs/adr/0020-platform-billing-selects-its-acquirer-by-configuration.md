# ADR-0020: Platform Billing Selects Its Acquirer by Configuration

Trace ID: TRC-ADR-0020
Status: Accepted (#5031)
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
to boot.** `liqpay` is the default and the only name registered today; its behaviour is unchanged.

Three rules carry the decision:

1. **An acquirer is the whole set of three seams, not just the request signer.** `IBillingProvider`,
   `IBillingSignatureVerifier` and `IBillingHttpTransport` are registered together, in one branch of
   `PlatformBillingProviderServiceCollectionExtensions.AddPlatformBillingProvider`. A half-swapped set —
   signing with acquirer A, validating acquirer B's callbacks — fails as an unexplained rejection of every
   real payment rather than as a refusal to boot.
2. **A name nobody registered throws `platform.billing.provider_not_supported` at startup.** It must not
   fall back to the default: falling back bills through LiqPay on a stand whose operator and whose runbook
   both say otherwise, and the only symptom is money arriving in the wrong merchant account, discovered at
   reconciliation. Empty or absent means "not configured" — the default — because that is what
   `.env.example` ships.
3. **Adding an acquirer touches no command.** It is three classes plus one `case`. The commands, the
   `Subscription` aggregate and the reconcile handler depend on the ports only, and continue to.

`PlatformBillingProviderSelectionTests` pins all three, including the refusal — if that test ever passes by
resolving LiqPay, the selection has become decoration.

## What a second acquirer must implement

**`IBillingProvider`** — builds a signed request; it never executes one.

| Method | What the acquirer must support |
|---|---|
| `BuildHostedCaptureRequest` | A hosted (browser) flow that both charges and returns a **reusable off-session token** for later renewals. FlowOS drives the renewal schedule itself, so a provider-managed subscription/recurring product is **not** an acceptable substitute (DEC-067). |
| `BuildTokenChargeRequest` | A server-side off-session charge against that stored token, with no browser present. |
| `BuildStatusRequest` | A **read-only** re-query of one order by its id, which can never move money — this is how a charge whose callback was lost is settled instead of re-charged (#3216). An acquirer with no such query cannot be adopted without replacing that recovery path. |

**`IBillingSignatureVerifier`** — verifies the callback over the raw payload, before anything is decoded.
An acquirer whose webhook carries no verifiable signature (or a bearer/IP-allowlist scheme instead) needs
this port satisfied some other way; the reconcile handler will not mutate a row without it.

**`IBillingHttpTransport`** — posts the signed request and reports **`Delivered` vs `TransportError` only**.
A transport error is *not* a charge failure: the money may well have moved, so the charge stays in flight
and dunning must not start. The synchronous response body is for logging and must never drive a transition.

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
- **The card token, mask and brand ride the capture callback**, which is what makes a card-on-file storable.

## Consequences

- The single point of failure is now a one-line configuration change plus an adapter, instead of a change to
  the composition root and every registration around it.
- **The callback vocabulary is still LiqPay's**, and this ADR does not change that: `ReconcileBilling
  WebhookHandler` decodes base64 JSON with LiqPay field names (`order_id`, `status`, `token`,
  `sender_card_mask2`, `sender_card_type`) and classifies against LiqPay status words (`success`, `sandbox`,
  `failure`, `error`). A second acquirer must therefore ship an adapter that translates its callback into
  that shape, or that decode/classify step must move behind a port first — tracked as #5041. Named here
  rather than left for the next reader to discover mid-integration.
- `PlatformBillingOptions` keeps its LiqPay-named keys (`LiqPayPublicKey`/`LiqPayPrivateKey`) — they are
  deployed secrets in every stand's compose and SOPS store, and renaming them is a deployment change, not a
  code one. A second acquirer adds its own keys alongside.
- **The setting is not forwarded by either compose file yet.** `staging/compose.yaml` and
  `prod/compose.yaml` pass `PlatformBilling__LiqPayPublicKey/__LiqPayPrivateKey/__ServerCallbackUrl/
  __AllowSandboxSuccess` and nothing else, so a `PlatformBilling__Provider` set in a host `.env` never
  reaches the container: it binds empty, the fail-fast never fires, and billing continues through LiqPay.
  That is flowos-ops#1123's shape again; tracked as flowos-ops#1658 and to be closed before the selector is
  real in any deployed environment. It costs nothing today, because LiqPay is also the default.
- **The landing footer's acquirer mark does not read the setting** — it is literal markup in `Home.razor`
  (#5021, a LiqPay merchant requirement), so a second acquirer is four changes, not three.
- One callback route is shared by all acquirers. Since only the selected one is registered, there is no
  ambiguity about which verifier a payload is checked against.
- **Not decided here:** runtime failover between two live acquirers, or per-subject routing. The selection
  is per stand and read once at startup, which is what an acquirer outage of the 2026-09-03 kind needs (a
  configuration change and a restart), and it is deliberately less than a dual-rail billing system.
