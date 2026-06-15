# Settlement Contour & Entitlement — Design Resolutions (S4)

Trace ID: TRC-DOCS-NORM-S4-001
Status: Append-only design-resolution log from the normalization session (S4, 2026-06-14).
These are owner-confirmed PRODUCT DESIGN resolutions for the settlement (money) contour,
kept separate from the discrepancy register (which tracks doc drift). They are candidates
for consolidation into payment-patterns.md + decision-log (DEC) via Claude Code — the owner
declares DEC numbers, not the session. All resolutions sit ENTIRELY in the settlement
contour, which is OUTSIDE the trust contour (DISC-003 / GOV-FLAG-B).

Related: patterns/payment-patterns.md (TRC-PATTERN-PAYMENT-001), invariants INV-PAY-*,
trust-mechanism-spec §Act, role-spaces-ux, place-characteristics-schema.md.

---

## RES-S4-1 — Settlement contour: online + offline, multiple flows

The money contour is fully separate from trust (DISC-003). It supports variation by design.

- **Modes per flow:** each payment may be **online** (provider, e.g. LiqPay) or **offline**
  (a recorded FACT — "settled in cash / outside the system"; the system knows the fact, not
  the funds).
- **Flows:**
  - student → session fee (online at registration / on the day; or offline, host records).
  - teacher → host rent (the teacher↔host edge; online or offline).
  - host/studio → teacher payout (reverse flow; online or offline).
- **Offline = recorded fact, not held funds.** The system never moves or holds the money for
  offline; it records that settlement happened (or did not).

## RES-S4-2 — Prepayment at registration = a form of COMMITMENT, not presence, not trust-priority

Owner-confirmed, reconciles with GOV-FLAG-A:
- Prepayment is part of the **commitment (Намір / "word")**, NOT the act's constitution.
  **Presence (the "deed") still constitutes the act** — paying ≠ attending (GOV-FLAG-A holds).
- **In the TRUST contour, a paid commitment and an unpaid commitment are INDISTINGUISHABLE.**
  Both are the same "word" (intention). Prepayment buys no advantage in trust — money confers
  no trust priority (an indirect face of invariant 4: Довіра is non-convertible, so money
  cannot convert into trust even via "weightier commitment").
- The difference between paid and unpaid commitment exists ONLY in the settlement contour
  (funds moved / not). The trust contour does not see it.
- **No-show after prepayment:** the act did not occur (no presence → no act). Various scenarios
  are possible and they are the **participants'** to resolve (refund policy, forgiveness, or
  counting it as a broken word↔deed) — responsibility for fulfilling/not-fulfilling the
  commitment, and the assessment of fit-to-commitment, lie with the participants, NOT the
  system (DISC-003 / owner point 2). Refund is a settlement-contour policy, decoupled from trust.

## RES-S4-3 — System holds NO funds; it MAY hold a state unit ("entitlement")

Owner-confirmed: **no storage of money in the system, ever.** But the system MAY hold its own
**unit of state** to resolve situations needing preserved state — without holding funds.

- **Entitlement** (working term, NOT a sanctioned model term yet): a value object representing
  a **right / obligation to a specific service**, e.g. "student is owed one session", "student
  has a right to access (N or unlimited) sessions with this teacher/host".
- **Holds STATE, not money.** Real funds moved directly (student↔teacher / student↔host) or
  not at all (offline) — the platform is never a custodian/transmitter.
- **Use cases:** class reschedule (instead of refunding live money, hold "one session owed",
  redeemed on re-registration); a teacher-who-is-also-host granting a student a lifetime pass
  ("unlimited access" right).
- **HARD BOUNDARY — entitlement must NOT become quasi-money:** it is a right to a **specific
  service in a specific context** (a session with this teacher/host), **non-transferable and
  non-tradeable**. The moment it can be transferred, exchanged, accumulated, or traded it
  becomes quasi-currency → reintroduces money-transmitter exposure AND threatens Article II
  (Довіра never sold/traded; an entitlement convertible to/from trust would break that line).
  Entitlement = right to fulfilment of a concrete obligation; NOT a wallet, NOT a balance.

## RES-S4-4 — Split / distribution of funds by pre-agreed terms = POST-MVP

Owner-confirmed: "split definitely post-MVP."
- Desired eventually: funds distributed by pre-agreed terms (teacher share, host rent share,
  possibly platform share).
- **Constraints when it is built (carried, not now):**
  - System = **recorder of terms + calculator of the split**, NEVER a custodian/treasurer of
    funds. Execution (actual movement) goes through the payment provider, not the platform
    (else money-transmitter — legal layer, conflicts with zero-infra-overhead).
  - The pre-agreed terms are an attribute of the **teacher↔host relationship** (rent lives on
    that edge). The system records and computes; participants/provider execute.
  - **Split is an ONLINE-contour option only** — offline (cash) has no division point, so it
    stays manual/recorded-fact. The model must allow split to be absent.
- **MVP now:** lay down the flow model (online/offline, the three flows, prepayment-as-commitment,
  entitlement) WITHOUT auto-split. Split is a deferred capability with the legal layer (like the
  civic-org entity).

---

## S4 reading results (payment-patterns.md + place-characteristics-schema.md, read 2026-06-14)

### Confirms (our resolutions already partly encoded)
- payment-patterns.md confirms INV-PAY-004: "separate client-to-studio from studio-to-platform
  billing", "do not share state models between these two payment domains". Two lanes confirmed.
- **payment-patterns.md already distinguishes "internal credits/wallet accounting" from
  "external money/payment provider states"** and requires "internal credit transactions
  auditable and idempotent". → **"entitlement" (RES-S4-3) is likely the existing INTERNAL
  CREDIT concept, not a new entity** (hard-rule №6 satisfied). Do NOT introduce a new term;
  map entitlement onto internal-credit (Payments) + membership (Memberships) — see below.
- place-characteristics-schema.md confirms DISC-008: Location/Address/coordinates are on the
  **Studio (Host facet) declaration side** — geo hangs on the Host facet, not the Teacher. ✓
- place-schema confirms the altruism node: "free space = altruistic act × M > 1.0" is already
  noted (Pricing/cost open fields) — consistent with DISC-002/003.

### DISC-014 — payment-patterns.md has NO offline mode; rent (teacher→host) lane absent
- **Severity:** MED (gap, not contradiction)
- **Route:** claude-code (extend payment-patterns.md) + owner (rent lane decision)
- **Finding:** payment-patterns.md workflow is entirely LiqPay online (checkout → redirect →
  callback → webhook → reconcile). The owner's **offline mode** (cash, recorded fact) is not
  represented. Also only two flows named (client→studio, studio→platform); **teacher→host rent**
  (RES-S4-1 / S2 third-lane question) is absent.
- **Action:** extend payment-patterns.md with (a) an **offline/recorded-fact** settlement mode
  (no funds moved/held; status = a recorded fact), and (b) the teacher→host **rent** flow —
  owner decides if it is a sub-case of client→studio or a **third lane** with its own
  separation rule (open, carried from S2). Keep "internal credit ≠ external money" boundary.
- **Terminology caution:** payment-patterns says "credits/**wallet**". "Wallet" reads like a
  money balance; owner said "no storage of funds". Reconcile: internal **credit** = a state/
  right (entitlement), NOT a money wallet. Verify the code is not a money-balance "wallet".

### DISC-015 — place-schema "Studio declares vs Practitioner expects" uses the legacy two-actor framing
- **Severity:** MED (same root as DISC-011 — pre-facet identity model)
- **Route:** claude-code (align to facet model) ; owner aware
- **Finding:** place-characteristics-schema.md frames "**System matches Practitioner expectations
  against Studio declarations**" as two separate actors in a transaction. Under the facet model,
  Studio = Host facet, Practitioner = Teacher facet — possibly **the same person** (a teacher
  renting/owning their own space activates both). The doc predates the facet model and carries
  the same role-as-account-type split as DISC-011. Edge case unhandled: when host==teacher (one
  person), the "match" is self-to-self.
- **Action:** claude-code — reframe place-schema actors as **facets** (Host-facet declares,
  Teacher-facet expects), handle the host==teacher collapse (no self-match needed; the place is
  simply the teacher's own). Same reconciliation pass as DISC-011 (identity → facet).

### Augments existing DISC
- **DISC-002 (multiplier shown live):** add place-characteristics-schema.md as ANOTHER instance —
  it states "free space = altruistic act × M > 1.0" without the DEC-027 neutral-until-community
  note. Same forward-only clarification applies.
- **DISC-001 (mastery-map):** place-schema references `mastery-map.md` **twice** as the source of
  the **discipline taxonomy** ("already needed for mastery-map.md"). Strong signal that mastery-map
  is NOT a dead Щаблі corpse but a **live practice-domain carrier** (discipline taxonomy, which
  spec permits outside the trust ledger). → S5 priority shifts: mastery-map likely "rename /
  disentangle from Щаблі", NOT "delete". Verify in S5.

### Entitlement mapping (resolves the "new entity?" question)
- "Owed a session" (after reschedule) → **internal credit** (Payments module, already exists).
- "Lifetime / N-session pass" → **membership** (Memberships module, already exists).
- "Entitlement" is an UMBRELLA over existing credit + membership, NOT a new aggregate. The hard
  boundary (non-transferable, non-tradeable, not a wallet) applies to both. Verify both modules
  hold STATE/right, not a money balance.

## Still open after S4
- Rent (teacher→host) lane: sub-case of client→studio or third lane? (owner decision, DISC-014.)
- Verify Memberships + Payments-internal-credit hold rights/state, not money balances.
- "Wallet" terminology in payment-patterns vs "no funds stored" — reconcile (DISC-014 caution).
