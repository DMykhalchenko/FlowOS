# ADR-0009: Hosting Region & Ukrainian Bank Integration (Privat / Mono)

- Status: Proposed (research note feeding ADR-0008)
- Date: 2026-06-09
- Trace ID: TRC-ADR-0009
- Relates to: [ADR-0008](0008-cloud-hosting-and-cloudflare-edge.md) (Cloud Hosting & Cloudflare Edge),
  `deployment.md` (TRC-DEPLOY-001)
- Decision driver: future integration with **monobank Acquiring** and **PrivatBank / LiqPay**
  for accepting payments from Ukrainian studios.

## Observation / Problem Definition

ADR-0008 fixed the topology (single VPS + Podman Compose, Cloudflare Tunnel egress-only,
self-hosted Postgres, `pg_dump` -> R2) and named **Hetzner (EU, ~EUR 4.5-9/mo)** as the host.
Two open questions arose:

1. Should the VPS be hosted **in Ukraine** instead of the EU?
2. Does the planned **Privat / Mono payment integration** force a Ukrainian IP or
   data-residency requirement that would override the ADR-0008 host choice?

## Hypotheses

- **H1** - Ukrainian hosting is needed for low latency to Ukrainian users.
- **H2** - The bank APIs require a **Ukrainian source IP** (outbound allowlist / geo-filter)
  for API calls, forcing a UA-located egress.
- **H3** - The bank integration imposes a **data-residency** obligation (store data in UA).
- **H4** - None of the above bind the host location; EU hosting remains correct, and any
  UA-specific need is narrow and solvable without relocating the whole host.

## Experiments / Tests

### Latency / edge (tests H1)

Origin sits behind **Cloudflare Tunnel with zero inbound ports** (ADR-0008). User traffic
terminates at the Cloudflare edge, not at the origin VPS. Therefore origin geolocation is
largely decoupled from user-perceived latency - the edge already pulls content close to the
user. **H1 is not supported** for this topology.

### Bank API requirements (tests H2, H3)

Findings from official documentation (read 2026-06-09):

**monobank Acquiring** (`api.monobank.ua/docs/acquiring.html`):

- API root is `https://api.monobank.ua`. Auth is by **token** (`X-Token`) from the merchant
  cabinet (`fop.monobank.ua` for FOP, or test token from `api.monobank.ua`). No documented
  requirement for a Ukrainian **source IP** on outbound calls.
- Payment status changes are delivered by **webhook**: the acquiring backend performs up to
  **3 POST attempts** until it receives `HTTP 200 OK`, signing the body with **ECDSA** in the
  `X-Sign` header (verify against the merchant public key from `api.monobank.ua/api/merchant/pubkey`).
- **Three encoding facts that sentence does not carry, each of which silently defeats verification**
  (re-read against the live doc 2026-09-03, #5050/#5051 — the implementation got all three wrong and
  every callback failed the signature check for months, indistinguishable from a forgery):
  - `GET /api/merchant/pubkey` **requires `X-Token`** — an unauthenticated call is a documented `400`,
    not a key. The token is per-tenant here, so the key fetch is not something a process-wide singleton
    can do on its own.
  - The `key` it returns is **base64 of a PEM block**, not a PEM block. .NET's `ImportFromPem` throws on
    the raw value.
  - `X-Sign` is a **DER (ASN.1 SEQUENCE)** ECDSA signature — the doc's samples verify it with Go
    `ecdsa.VerifyASN1` and PHP `openssl_verify`. .NET's `ECDsa.VerifyData` defaults to IEEE P1363 and
    rejects every DER signature unless `DSASignatureFormat.Rfc3279DerSequence` is named explicitly.
  - The doc also states the cache contract: keep the key, and **re-fetch when verification stops
    working** — that is how a key rotation is survived, and omitting it turns one rotation into a
    permanent outage.
- **Operational caveat (community-confirmed):** if your endpoint repeatedly answers with a
  non-200 status, **your IP can be temporarily banned**. The webhook handler must be wrapped
  in try/catch and must always return 200 once the signature is verified. This is an
  application-robustness requirement, **not** a geo requirement.
- A **test environment** is available to all bank clients without a terminal/permit.

**PrivatBank / LiqPay** (`liqpay.ua/doc`, `en.privatbank.ua/business/business-connect-liqpay`):

- Internet acquiring is provided via **LiqPay** (PrivatBank's payment product).
- **Merchant eligibility is geo-bound to the entity, not the server:** payments can be
  accepted by **entrepreneurs / legal entities registered in Ukraine**. You may settle to an
  account at another bank.
- Integration is **public-key/private-key + signature**; the **Callback** is verified by
  comparing a computed `signature` against the one LiqPay sends. Private-API features require a
  request that LiqPay answers within ~48h.
- No documented requirement for a Ukrainian **source IP** on the merchant's server.

Conclusion of tests: the **constraint is on the legal entity** (must be UA-registered) and on
**application correctness** (sign verification, always-200 webhooks), **not** on where the
server physically runs. **H2 not supported** by docs; **H3 reduces to "be a UA-registered
merchant", satisfied by the business, not the host.** EU hosting (GDPR-adequacy zone) is
accepted by the UA regulator and does not block acquiring.

### Reliability / war-risk (informs H4)

For a **prod** service with self-hosted Postgres and **no PITR** (ADR-0008: nightly + pre-deploy
dumps only), the dominant risks are (a) **physical/power availability** of the host and
(b) **stable egress** for the Cloudflare Tunnel and for outbound bank API calls. EU datacenters
(Hetzner Nuremberg / OVH Warsaw) score higher on both than in-country hosting under wartime
grid/connectivity conditions. Backups already leave the country (`pg_dump` -> Cloudflare R2),
so co-locating the host in the EU keeps **availability** consistent with the existing
**durability** strategy.

## Analysis

| Hypothesis | Verdict | Basis |
|---|---|---|
| H1 latency needs UA host | Rejected | Cloudflare edge decouples origin location from UX |
| H2 bank API needs UA source IP | Rejected | No such requirement in monobank/LiqPay docs |
| H3 data residency forces UA host | Rejected (narrowed) | Requirement is UA-registered **merchant**, not UA server; EU is adequacy zone |
| H4 EU host correct; UA needs narrow | **Accepted** | Reliability + egress favor EU; any UA need is solvable per below |

## Conclusion / Theory

**Keep the host in the EU as decided in ADR-0008 (Hetzner CX32 baseline).** The planned
Privat/Mono integration does **not** require a Ukrainian server or Ukrainian data residency;
it requires a **Ukraine-registered merchant entity** and **correct signature/webhook handling**.
EU hosting is compatible with both and is more reliable for a no-PITR prod under current
conditions.

A Ukrainian provider remains worth considering **only** for non-technical reasons:
- **UAH billing** (avoids FX / foreign-card friction paying Hetzner) - solvable by choosing a
  **Ukrainian provider that offers an EU datacenter location**, getting local billing/support
  with EU-grade reliability.

## Predictions / Next Steps

If this conclusion is correct:

1. **Verify before building** (cheap, ~30 min): re-read the live monobank Acquiring and LiqPay
   integration pages at integration time to confirm no IP allowlist clause has been added.
2. **Merchant prerequisite:** ensure the receiving entity is **UA-registered** (FOP/legal
   entity) - this is the actual gating requirement, independent of hosting.
3. **Webhook robustness (both providers):** the Cloudflare public hostname route already
   targets `http://web:8080`; the `/webhook` handler must
   (a) verify the signature (monobank ECDSA `X-Sign`; LiqPay `signature`),
   (b) **always return HTTP 200** after verification to avoid IP bans / retries,
   (c) be idempotent (monobank retries up to 3x).
4. **Egress fallback (only if a UA source IP is ever required):** do **not** relocate the host.
   Instead route only the bank-API calls through a small **UA egress proxy**, keeping the EU
   origin. Record as a contingency, not a current task.
5. **Secrets:** bank tokens/keys (`MONO_TOKEN`, `LIQPAY_PUBLIC_KEY`, `LIQPAY_PRIVATE_KEY`) live
   in the gitignored host `.env` alongside `CLOUDFLARE_TUNNEL_TOKEN` (never committed), per the
   config-vs-secrets split in `deployment.md`.

## Open Questions (to close at integration time)

- Acquiring vs open-banking: this note assumes **acquiring** (no card data stored on origin).
  If **open banking / statements** (Mono corporate, Privat openbanking) is added, revisit
  data-handling and consent requirements.
- Confirm LiqPay private-API features needed (if any) and file the ~48h activation request.

## Related Documents

- [ADR-0008](0008-cloud-hosting-and-cloudflare-edge.md) - hosting & edge (this note feeds it)
- `deployment.md` (TRC-DEPLOY-001) - target topology, config-vs-secrets, `.env` contract
- monobank Acquiring docs - `https://api.monobank.ua/docs/acquiring.html`
- monobank webhook signature verification - `https://monobank.ua/api-docs/acquiring/dev/webhooks/verify`
- LiqPay docs / Callback - `https://www.liqpay.ua/doc/api/callback`
- LiqPay merchant eligibility - `https://en.privatbank.ua/business/business-connect-liqpay`
