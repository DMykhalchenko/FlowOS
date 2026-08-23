# Pre-Launch Groundwork — "На земле" перед открытием

Trace ID: TRC-PRELAUNCH-001
Status: DRAFT checklist — practical "ground" tasks before the platform can legally take
money and operate. **NOT legal/financial/tax advice.** Every item here is "what to confirm
with a qualified specialist (lawyer / accountant / податковий консультант)", not a settled
answer. Ukrainian law (ФОП, taxes, licensing) changes; verify current rules.
Source: owner working session 2026-06-16 + web research (2026 rules).
Related:
- pre-launch-analysis.md (TRC-PRELAUNCH-001 analysis companion) — consistency gaps (severity), required legal-documents list, and Track A/B open-decision map derived from this checklist (#1172).
- funding-thesis.md (TRC-FUNDING-001) — the two-contour structure these forms must serve.
- market-thesis.md (TRC-MARKET-THESIS-001) — 0% practitioner cut, income contour only.
- governance-proposal-ownership-model.md (TRC-GOV-OWNERSHIP-001) — civic-org as rights holder.

---

## Critical framing — two different "openings"

Do not conflate these:

1. **Legal opening** (forms, bank account, taxes) — so the project can lawfully take money.
2. **Product opening** (the platform is technically ready to launch) — separate track.

And the project has a **two-contour structure** (from the ownership model), which means the
legal setup is not "just open a ФОП" — it must serve both contours:

- **Rights contour** — a **non-commercial entity** (планується громадське об'єднання / ГО —
  civic organisation) holds the bound rights to the core. Deferred to post-MVP per existing
  decisions, but the *intent* shapes which commercial form to pick now.
- **Income contour** — a **commercial form** (ФОП or company) that earns from amplification
  tools and can legally accept payments.

> **Terminology note:** "НКО" (некоммерческая организация / некомерційна організація) =
> the non-commercial entity that holds the bound rights to the core. In Ukrainian legal form
> this is a **ГО (громадське об'єднання)** — civic organisation. This checklist covers
> ФОП (commercial / income contour), ГО/НКО (rights contour), and the supporting items.

---

## Track A — Commercial form (income contour): legally take money

### A1. Choose the form
- **ФОП** (фізична особа-підприємець) — simplest, fastest, lowest overhead. Likely the
  MVP-stage choice for the income contour. Decision: ФОП vs ТОВ (LLC) — affects liability,
  investor-readiness (steward/golden-share later may need a company, not a ФОП), and taxes.
  → Confirm with lawyer, **considering the funding-thesis** (steward capital may later require
  a company form for the income contour — picking ФОП now may mean converting later).

### A2. КВЕД codes (activity classification)
- Pick КВЕД codes matching the activity: software/IT services, online platform, information
  services. The platform brokers bookings + sells amplification tools → likely IT/services codes.
- → A lawyer/accountant confirms the exact codes (wrong codes cause tax problems later).

### A3. Tax system — Єдиний податок group
- **ФОП 3rd group** is the most flexible for IT/online: no client restrictions, employees
  allowed, works with Ukraine + abroad. New 2026 rates apply (єдиний податок + військовий
  збір changed from 1 Jan 2026) → get current rates from accountant.
- Groups 1–2 are too restrictive for a platform; 3rd group is the usual IT choice. General
  system only if turnover/structure demands.
- → Accountant confirms group + current 2026 rates (єдиний податок, військовий збір, ЄСВ).

### A4. Register the ФОП
- Steps (2026): define activity → choose КВЕД → choose tax system → register (online via
  Дія / state portal possible) → receive confirming documents.
- Online registration via Дія is available; the 2025–2026 civil-society/digital plan is
  simplifying registrations.

### A5. Business bank account (РАХУНОК ФОП) — CRITICAL
- **Open a separate ФОП-status account immediately after registration.** All client payments
  must go to it — **NOT to a personal card**. (Mixing personal and ФОП accounts is a common,
  costly mistake.)
- If using Payoneer / foreign platforms: funds received abroad must be transferred to the
  Ukrainian ФОП account **by year-end** to keep the simplified-system preferential rate.
- → Bank choice (which Ukrainian bank, fees, IT-friendliness) — owner decision; mono/privat/
  others have ФОП onboarding.

### A6. Payment provider integration
- The product already lists **LiqPay** (and the stack mentions payment integrations). The
  commercial account must connect to the chosen provider (LiqPay/others) so the platform can
  process online settlement for the **settlement contour** (separate from trust).
- Reminder from the trust model: the system records settlement as fact; for online it routes
  through the provider; it does **not** hold funds. The legal/payment setup must respect this.

### A7. РРО / касовий апарат (cash register / software RRO)
- ФОП 3rd group **may** need a РРО/ПРРО depending on activity and turnover thresholds (rules
  tightened in recent years). Online services have specific rules.
- → Accountant confirms whether ПРРО (software RRO) is required for this activity/turnover.

### A8. Accounting setup
- Первинні документи, облік доходу, payment reconciliation. Decide: accountant vs service
  (taxer/вчасно-type) vs self. For a platform handling many small payments, an accountant or
  automated service is strongly advisable.

---

## Track B — Non-commercial form (rights contour): ГО / civic organisation

Per the ownership model, the **rights to the core** are held by a non-commercial entity so
they stay bound (open, non-saleable, pass to community). This is **deferred to post-MVP** in
existing decisions — but listed here so it is not forgotten.

### B1. Громадське об'єднання (ГО) registration
- Register a civic organisation as the rights-holding entity. 2025–2026 Action Plan simplifies
  this (online registration, model statutes — типові статути).
- The ГО statute must encode the bound-rights principle (rights open, non-saleable, pass to
  community) — this is where the constitution meets legal form. **Needs a lawyer familiar with
  ГО + IP/licensing.**

### B2. Rights assignment / licensing structure
- How the core (code, trademark, the Довіра mechanism) is held by the ГО, and how the
  commercial entity (Track A) is licensed to use it for the income contour. This is the legal
  expression of the **two contours** + the **golden-share / steward** intent.
- → Specialist lawyer (IP + steward-ownership / civic-org). Functional equivalent of
  golden-share in Ukrainian jurisdiction is an open question (funding-thesis OQ2).

### B3. Status / timing
- Deferred to post-MVP per existing decisions. But the **commercial form choice (A1)** should
  be made with this future structure in mind, to avoid costly conversion later.

---

## Track C — Product/IP groundwork (not a legal form, but "on the ground")

### C1. Trademark / name
- "FlowOS" / the "flow" wordmark — consider trademark registration (Ukraine, possibly EU/intl)
  to protect the brand before public launch. → IP lawyer.

### C2. Domain + email + infrastructure
- Domain registration, business email, hosting/infra accounts under the right entity (not
  personal), so ownership is clean from day one.

### C3. Legal documents for the product
- Terms of Service, Privacy Policy (GDPR — the product already has GDPR export/erase endpoints),
  user agreement. The trust model + data handling (Довіра, opaque subject refs, DEC-022) have
  privacy implications the Privacy Policy must reflect.
- Data processing: the platform holds personal data (contacts, bookings) → GDPR + Ukrainian
  data-protection compliance. → Lawyer.
- **Signing:** no tenant onboarding step today produces a *signed* agreement — a studio just
  starts using the product. `decision-log.md` DEC-087 records the e-signature path: Vchasno
  (Вчасно.ЕДО/КЕП), operational via Vchasno's own web UI for now (upload/send by hand once this
  item produces text), API integration deferred until there's onboarding volume to justify it.
  Diia (Дія.Підпис) does not fit — see DEC-087 for why. Vchasno account creation itself needs
  Track A (business registration) done first, so it is not yet actionable.

### C4. Payment + refund + cancellation policy
- The settlement contour (online/offline), entitlement (state not money, non-transferable),
  cancellation-with-reason (from the trust spec) need to be expressed in user-facing legal terms.

---

## Track D — Pre-launch validation gate (from existing decisions)

### D1. G0 — empirical validation
- Before heavy irreversible build (and arguably before committing to the full legal structure
  cost), the G0 gate (real conversations with teachers/students/hosts) should be passed. See
  the G0 template in market-thesis.md. This is "ground" work too — talking to real people.

---

## Suggested order (practical, not legal advice)

1. **G0 validation** (talk to real people) — cheap, de-risks everything below.
2. **Decide commercial form** (A1) with the two-contour future in mind — lawyer consult.
3. **Register ФОП** (A4) + **open ФОП bank account** (A5) — unlocks taking money.
4. **Tax group + accountant** (A3, A8) + **РРО check** (A7).
5. **Payment provider** (A6) wired to the account.
6. **Product legal docs** (C3, C4) before public launch.
7. **Trademark** (C1) before/around public launch.
8. **ГО + rights structure** (Track B) — post-MVP, but plan A1 around it now.

---

## What needs a specialist (do NOT decide solo)
- Form choice (ФОП vs company) given the steward/golden-share future — **lawyer + the
  funding-thesis**.
- КВЕД codes, tax group, РРО requirement, current 2026 rates — **accountant**.
- ГО statute encoding bound rights; rights-assignment/licensing between contours;
  golden-share equivalent — **specialist lawyer (IP + civic-org + steward-ownership)**.
- ToS/Privacy/GDPR — **lawyer**.

## Open questions for the owner
1. "НКО" = ГО (громадське об'єднання) as rights-holding non-commercial entity — confirmed by owner.
2. ФОП vs company for the income contour, given steward capital may later need a company.
3. Pre- or post-G0 timing for the legal-structure spend.
4. Which bank / payment provider (LiqPay already in stack).
