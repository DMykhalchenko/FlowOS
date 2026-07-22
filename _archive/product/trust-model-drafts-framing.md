<!--
CONSOLIDATED — this file has been processed into docs/product/trust-mechanism-spec.md
(TRC-TRUST-MECH-SPEC-001). It is retained here as a historical record of how decisions
were reached. Do not edit.

ANNOTATION (DISC-010, T6-4, 2026-06-15): The provisional sorting in this file is a
FRAMING LENS, not final verdicts. The later spec decisions supersede several provisional
calls. Specifically: TrustRank was listed under "Survives — KEEP (strong)" with "TrustRank
vs invariant 2" as the sharpest open question. The verdict in trust-mechanism-spec.md
§TrustRank: REMOVED — it violates invariant 2 (no hearsay). The provisional KEEP
was reversed. All other provisional sortings should be read as the framing agenda, not
the outcome; the outcome is in trust-mechanism-spec.md.
-->

# Trust Model Drafts — Framing for Working Through Them

Trace ID: TRC-TRUST-DRAFTS-FRAMING-001
Status: Framing / criterion for working through the trust-model drafts. NOT verdicts
yet — this fixes the LENS through which each draft proposition is judged, so the
review doesn't drift. Verdicts come next, one proposition at a time.
Source drafts (Drive folder `trust-model`, authored 2026-06-12, owner): Trust Wallet,
Trust Rank, Trust Ledger Architecture, Trust Mathematics, Trust Variables, Trust
Factors Model, Trust Economy Whitepaper, Trust Economy & Ledger Model.
Theory base cited by owner: Ильин (psychology of trust/faith), Covey ("Speed of Trust").
Checked against: product-constitution.md, trust-economy.md (7 invariants).

---

## The decisive reframing (owner)

Covey's model optimises trust **inside** an existing environment that is "porочна по
определению" — i.e. an environment whose telos is *efficiency*. There, trust is
lubricant: it makes transactions in that system faster/cheaper. Covey's apparatus
(trust dividends/taxes, speed×cost, trust as capital) is built to raise efficiency
*within* that order.

FlowOS inverts the **telos**, not the apparatus:
- Not "trust so the system runs faster" (efficiency).
- But **trust as a moral constraint on the order itself** — a limiter that says
  "this is not allowed" even when it would be more efficient.
- Owner's phrase: **"SaaS-совесть"** — a SaaS conscience.

A conscience does not make you efficient. It tells you where the line is, even
against your own advantage. The constitution is that conscience, codified.

## What this changes about the drafts

We **keep Covey's mechanism, invert his purpose.** Same machinery (ledger, factors,
rank), opposite goal. Therefore each draft proposition is judged by a DEEPER
criterion than invariant-compliance:

> **Does this serve the conscience (a moral limiter) or efficiency (a lubricant
> within the order)?**

The 7 invariants are the *consequence* of choosing conscience as the telos. So a
proposition that serves efficiency-within-the-order AND violates an invariant is the
same watershed seen from two sides. The criterion is the telos; the invariants are
its codification.

## Provisional sorting under this criterion (NOT final — agenda for review)

### Survives — serves the conscience
- **Trust Ledger, immutable, balance derived from ledger** — conscience remembers
  acts; the record is the moral memory. (= invariant 6.) KEEP.
- **TrustRank ("who gave it, not how much")** — resists corruption of the signal:
  manufactured crowd-trust must not weigh as much as trust from the genuinely
  reliable. This is *anti-corruption*, a conscience function, not an efficiency
  optimisation. KEEP — strong; it answers the anti-gaming/collusion gap.
- **Domain-scoped trust (by area/discipline)** — trust is not a fungible global
  score; it is contextual. Fits у-син/discipline. KEEP (as derivation, not a stored
  fungible number).
- **Поручительство / co-signing risk** — willingness to answer for another is a
  *moral* act. KEEP the idea — but as co-signature of risk, NOT transfer of balance.

### Must be re-formed — right idea, wrong (efficiency) mechanism
- **Delegation/Порука as "transferring part of one's trust"** — transfer violates
  non-convertibility (inv. 4). Re-form as co-signed risk (guarantor binds their own
  standing to the outcome), not a transfer of balance.
- **Temporal weight (freshness)** — as *display/derivation* of relevance it may be
  fine; as **decay of the balance** it violates inv. 1 (no time-based decay). Re-form
  as a presentation/derivation concern, never as ledger mutation. (Likely just drop.)
- **Trust factors (Integrity/Intent/Capability/Results + amplifiers)** — usable as
  *interpretation* of what an act signals, but must derive from acts, not be
  directly editable scores. Re-form into act-derived signals.

### Falls away — serves efficiency-within-the-order, not conscience
- **TrustMarket ("choose by Trust Score")** — a market in trust contradicts Article
  II.1 (Довіра never sold/traded) and the whole conscience telos. A conscience is
  not a marketplace. DROP.
- **TrustROI ("value / invested trust")** — "invested trust" reintroduces
  trust-as-capital-for-extraction; efficiency language. DROP as a core mechanic
  (may exist as private analytics only, never as a system-driving signal).
- **ApplyTrustDecay command** — efficiency/engagement mechanism (keep people
  "active"); violates inv. 1. DROP.
- **GrantTrust / RevokeTrust as direct commands** — trust granted by fiat, detached
  from a participated act; violates inv. 1–2. DROP as direct commands; trust only
  ever moves as a consequence of a participated public act.
- **TrustWallet with stored Decimal balance + UpdatedAt** — stored mutable balance
  violates inv. 6 (derived, not stored). DROP the stored-balance shape; balance is
  always derived from the ledger.

### Needs an explicit decision (cannot be sorted without owner)
- **TrustRank vs invariant 2 (no hearsay):** TrustRank weights *who* gave trust by
  *their* rank — but invariant 2 forbids third-party/hearsay signals. Is rank a
  *derivation over the participated-act graph* (each edge still from a direct
  participant — OK) or does it import transitive third-party influence (A's trust in
  C affects B via A's rank — possible inv. 2 conflict)? This is the sharpest open
  question and must be resolved before TrustRank is adopted.
- **Does any of this require a constitutional amendment** (governance/quorum), or
  does it all fit as *mechanism under the existing invariants*? Current read: it
  fits as mechanism (conscience telos = the invariants), so **no amendment needed**
  — but the TrustRank/inv-2 question above could change that.

---

## How we proceed (method, not yet decisions)
Work the drafts **one proposition at a time**, each through:
1. **Telos test:** conscience-limiter or efficiency-lubricant?
2. **Invariant check** (the codified consequence): which of the 7 does it honour/break?
3. Verdict: KEEP / RE-FORM (how) / DROP (why) / AMEND-CONSTITUTION (only if it must).
Slowly, sharpest-open-question-first (TrustRank vs inv. 2). This feeds GAP-1 + GAP-2
of the mechanism-gap map (the load-bearing wall: act → ledger → balance → weights).

## Honest note
The drafts are valuable raw thinking grounded in real theory (Ильин, Covey). The work
here is not to discard them but to **invert their telos** — keep the machinery that
serves a conscience, drop the machinery that only serves efficiency. The danger at
this phase is importing efficiency-mechanisms (Market, ROI, decay, fiat-grant) that
read as sophisticated but quietly convert the conscience back into a lubricant —
exactly what the constitution exists to prevent.
