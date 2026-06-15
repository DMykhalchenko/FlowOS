# Documentation Discrepancy Register

Trace ID: TRC-DOCS-NORM-REGISTER-001
Status: Active, append-only. Output of the per-session normalization plan
(TRC-DOCS-NORM-001). Each row is a DIAGNOSIS + ROUTING — not a fix. Fixes are
executed by the routed owner (Claude Code / governance / owner) in a separate pass.
Constitutional docs are never edited from a normalization session — flag only.

Severity: CRITICAL (load-bearing / constitutional / irreversible) · HIGH · MED · LOW
Route: claude-code (consolidate/merge/archive) · governance (quorum) · owner (decide Decided) · session (further diagnosis)

---

## PRINCIPLE-001 — Product telos (owner-stated 2026-06-14) — the resolving criterion

**"The system can only do what it can. The product's core function is an OVERLAY on the
ordinary interaction of actors, bringing trust into the circle of the explicit."**

This is the criterion by which "what the system does" questions are resolved:
- The system does NOT replace ordinary interaction (cash hand-to-hand, a teacher and host
  agreeing terms, trust that already exists between people).
- The system makes EXPLICIT what already happens implicitly — it surfaces/records/makes visible;
  it does not create, execute, or judge on people's behalf.
- "Can only do what it can" = the system is bounded to the role of overlay/witness, not agent.
  Where it would *do for* people (hold their funds, execute their contract, judge their trust),
  it exceeds its function.
This is the operational form of invariant 3 (records facts, does not judge) + constitution §3
(no agency), elevated to a product telos. It resolves DISC-008, DISC-014, and future "what does
the system do" nodes. Route: claude-code may quote it into narrative-foundation / human-first
spec as the stated function; owner may elevate to a DEC.

---

## S1 — Constitutional layer (read 2026-06-14)

Read: product-constitution.md (TRC-CONSTITUTION-001), trust-economy.md
(TRC-TRUST-ECONOMY-001), constitution-governance.md (TRC-CONSTITUTION-GOV-001),
invariants.md (TRC-DOMAIN-INVARIANTS-001).

### DISC-001 — Щаблі removed in spec, still load-bearing in constitution AND resurrected in mastery-map
- **Severity:** CRITICAL
- **Route:** governance (quorum) + claude-code (non-constitutional docs)
- **Finding:** RES-007 / trust-mechanism-spec.md / invariants.md INV-TRUST-001 declare
  Щаблі (Намір→Учень→Практик→Майстер→Наставник) **removed** (trust ≠ mastery). But Щаблі still
  appear, load-bearing, in FOUR places:
  1. `trust-economy.md` → whole section "Trust Milestones — Щаблі" (stages, W3C VC, DEC-026) is live.
  2. `product-constitution.md` Article III-B.2 → weight-parameter changes require *"quorum of
     actors who have reached Майстер щабель"* — community weight-governance keyed to a removed concept.
  3. `constitution-governance.md` Expansion policy → *"100 active practitioners with Майстер
     щабель"* trigger for community constitution ownership — void trigger.
  4. **(S5) `mastery-map.md`** → explicitly **RESURRECTS** Щаблі as "per-discipline" ("the Щаблі
     ladder is **retained**, applied per discipline"), and adds NEW Щаблі mechanics
     ("an Учень cannot have an Учень", "Наставник derived from having учні"). Direct contradiction
     of RES-007 on the load-bearing layer (see DISC-016).
- **Consequence (load-bearing):** the community-governance mechanism for trust weights
  (DEC-027 forward-only activation) lost its trigger — its gate (Майстер щабель) no longer exists.
- **Resolution (owner, 2026-06-14 — for governance quorum, NOT a silent edit):**
  Trust weights are formed by a **poll of participants** — actors who earn and spend trust.
  - Principle (constitutional, fixed): weights are determined by **participants, not the
    platform**, and not by code-contributors. This satisfies Article III-B's own rationale
    ("governed by the community of actors who earn and spend that trust").
  - Poll mechanics (channel, form, participation threshold, quorum) are **adaptive** — may
    change with available communication channels over time — provided: (a) it polls
    participants, not the platform/developers; (b) results are public, versioned, auditable;
    (c) the platform keeps veto only over proposals violating Articles I–II.
  - The poll forms **weight parameters ONLY** — never the trust of specific actors (keeps the
    inv-2 / no-hearsay boundary: governance of pricing, not a trust signal on anyone).
  - **Participation threshold** in the poll (equal vote vs proven participation) — left as a
    matter of poll mechanics (owner has no position yet), WITH a required anti-gaming property
    (the poll must resist vote-stuffing — same anti-gaming that removed TrustRank / forbade
    student↔student edges).
  - Constitution **ownership** Expansion (separate from weights): the contributor path already
    exists in constitution-governance Expansion ("external open-source contributor with 5+
    merged PRs"); the "100 Майстер" row is the void one to retire.
  - `trust-economy.md` §Щаблі: archive as a trust mechanism, or relocate "mastery" to a
    practice/discipline domain (spec allows mastery outside the Довіра ledger), per quorum.
- **Action:** governance task — Article III-B.2 + constitution-governance Expansion + trust-economy
  §Щаблі all change under quorum (Article V). mastery-map Щаблі-layer → claude-code (see DISC-016).
- **Supersedes/expands:** GOV-FLAG-C.

### DISC-002 — trust-economy.md §Multiplier presents multipliers as live; INV-TRUST-008 forces neutral
- **Severity:** HIGH
- **Route:** claude-code (sync trust-economy.md to DEC-027 / INV-TRUST-008 phrasing)
- **Finding:** `trust-economy.md` §"Act Weight Model — Multiplicative" presents the multiplier
  table as the **operative** model. But `invariants.md` INV-TRUST-008 is hard: *"multiplier is
  neutral (1.0) until community governance"* with a test that **throws** on a non-neutral
  multiplier. Doc reads "multipliers live, values TBD"; code reads "multipliers OFF until community."
  **Second instance (S4):** place-characteristics-schema.md states "free space = altruistic act ×
  M > 1.0" without the DEC-027 neutral-until-community note. Same drift.
- **Consequence:** a reader (incl. this session earlier) can believe the altruism multiplier is
  active. It is structurally forced to 1.0 and throws otherwise.
- **Action:** add to trust-economy.md §Multiplier (and the place-schema cost note) an explicit
  pre-community state note matching INV-TRUST-008 / DEC-027: model defined, multiplier forced
  neutral (1.0) until community governance, forward-only, no retro re-pricing. Ontology (multiplier
  exists) and phase (=1.0 now) coexist. Non-constitutional → claude-code may sync.

### DISC-003 — "trust = word↔deed match" (refined) — payment is outside the trust picture
- **Severity:** HIGH
- **Route:** owner-confirmed 2026-06-14 → claude-code (phrasing into spec/economy on consolidation)
- **Finding & resolution (owner, 2026-06-14):** Trust moves not by fact and not by payment, but
  by the **match between word and deed** — both are acts:
  - **Word** = intention (Намір) — an act: the declared nature of the act ("I will run this as
    community / I will attend / I will teach").
  - **Deed** = realisation of the intention — an act: did what was done match what was said.
  - Word matches deed → trust may grow (multiplier, when active). Word without deed → **risk of
    losing trust** — but that is the **participants' decision, not the system's**. The system
    records the declared intention and participant signals (facts); participants supply the value
    (invariant 3). Declaring altruism and not delivering is worse than doing nothing (negative
    deception multiplier in trust-economy §Multiplier).
  - **Payment is outside this picture.** Fee presence/absence is only ONE objective attribute a
    participant *may* weigh when judging whether the declared intention was genuine. It is never
    itself the source of a trust delta, and never a system judgment.
  - This dissolves the earlier "fee → ×M" oversimplification: altruism is not "session without
    fee"; it is "said community AND did community", verified by participants.
- **Action:** on consolidation, phrase GOV-FLAG-B in spec/economy as word↔deed match judged by
  participants; payment never a trust source. Clarification of invariant 3 — NOT a new DEC.

### DISC-004 — GOV-FLAG-A (§Act payment/presence) confirmed against constitutional layer
- **Severity:** MED
- **Route:** claude-code (terminology sync in trust-mechanism-spec §Act)
- **Finding:** trust-economy.md §"The Public Act" defines the act as observable/verifiable/
  attributable — presence-based, no payment in the constituting definition. This **supports**
  GOV-FLAG-A: the trust-mechanism-spec §Act table calling the student contribution
  "Payment/resource" is local terminology drift. The sequence diagram in the same spec
  ("client presence") matches the constitution.
- **Action:** claude-code, when consolidating: align trust-mechanism-spec §Act table to presence
  language. Consistent with constitution — not an amendment.

### DISC-005 — GOV-FLAG-B status: it is invariant 3, already constitutional
- **Severity:** LOW (informational)
- **Route:** owner (note)
- **Finding:** invariant 3 (trust-economy.md) already states the system records facts and does not
  judge; trust deltas flow from human participation, never system evaluation. The refined
  word↔deed framing (DISC-003) is a restatement, not a new decision. No new DEC needed — only a
  payment-context clarification.

### DISC-006 — Порука: deferred in gap-map, fully live in trust-economy.md  [S2 CONFIRMED]
- **Severity:** MED
- **Route:** claude-code (add deferral note to trust-economy §Порука)
- **Finding (confirmed in S2):** four sources, three agree it is deferred:
  - gap-map GAP-4: "removed from active design / possible future, not MVP."
  - trust-hardening-milestones.md: in the **deferred backlog** (not a milestone).
  - trust-model-drafts-framing.md: "KEEP the idea — but as **co-signed risk, NOT transfer of
    balance**" (re-form, not as-is).
  - trust-economy.md: full live §"Порука" + §"Tenant-Level Порука" — the only source presenting it
    as an active feature.
- **Action:** claude-code — add a deferral note to trust-economy §Порука ("designed, deferred
  post-MVP; co-signed risk not balance transfer; see gap-map GAP-4"). gap-map stays authoritative on
  scope. Verify no MVP implementation references Порука. Downgraded to MED-cleanup.

### DISC-007 — INV-AUTH-001 platform-role vs tenant-role separation — constraint on facet model
- **Severity:** MED (forward-link to S3)
- **Route:** session (S3) — RESOLVED via DISC-011
- **Finding:** invariants.md INV-AUTH-001 mandates *"Role assignments must respect platform-role
  vs tenant-role separation"* (Critical, `auth.role_scope_invalid`). The facet/spaces model
  must reconcile with this — resolved in DISC-011 (facets = identity/Dimension 1; platform authz =
  Dimension 2; host staff = host representation, not a role).

---

## S2 — Trust corpus (read 2026-06-14)

Read: trust-mechanism-resolutions.md (RES-001), trust-mechanism-resolutions-2.md (RES-002),
trust-model-drafts-framing.md, trust-hardening-milestones.md (+ trust-mechanism-spec.md and
gap-map from session start).

**Primary S2 result — consolidation is COMPLETE.** Every archived RES log carries an explicit
HTML marker: "CONSOLIDATED — processed into trust-mechanism-spec.md … retained as historical
record, do not edit." RES-001, RES-002, drafts-framing all marked. The S2 worry "are RES logs
fully consolidated" → **closed, yes.**

### DISC-010 — drafts-framing keeps TrustRank as "KEEP (strong)"; spec REMOVED it
- **Severity:** LOW (archival clarity)
- **Route:** claude-code (annotate archive marker)
- **Finding:** `trust-model-drafts-framing.md` (archived, CONSOLIDATED) lists TrustRank under
  "Survives … KEEP — strong" AND flags "TrustRank vs invariant 2 … sharpest open question." The
  later verdict (RES-001 / spec / INV-TRUST: **TrustRank REMOVED**, violates inv 2) reversed that
  provisional KEEP. The file is "framing, NOT verdicts," so expected — but a reader sees "KEEP
  strong" with no pointer it was removed.
- **Action:** claude-code — extend the CONSOLIDATED marker to note provisional sorting superseded by
  spec (e.g. TrustRank KEEP→REMOVED). Archival hygiene only.

### S2 note — hardening-milestones is a ready M6–M9 sequence (asset, not a discrepancy)
- `trust-hardening-milestones.md` sequences the wall into M6 (Довіра Foundation), M7 (Acts & Proof
  + Teacher↔Student relationship), M8 (Open Core), M9 (Governance transfer), gated by G0
  (market-thesis, 3 real people).
- **Cross-link:** the "student feed / facet / notifications" node worked this session is **M7
  territory** (practitioner-client-relationship-blueprint + act-and-presence-blueprint).
- **G0 status:** owner stated conversations were held → G0 effectively passed. **Action:** record
  go/no-go in market-thesis.md (G0 asks for it; currently unrecorded).

### S2 note — settlement contours: rent (teacher→host) — RESOLVED in S4 (see DISC-014 / RES-S4)
- INV-PAY-004 has two lanes (Client→Studio, Studio→Platform). Rent (teacher→host) resolved as
  **option C** (owner 2026-06-14): a recorded FACT on the teacher↔host edge, NOT a platform payment
  lane. See settlement-and-entitlement-resolutions.md.

---

## S3 — Facet model / roles / notifications (read 2026-06-14)

Read: authorization-model.md (TRC-AUTHZ-001), settings-ux.md (TRC-SETTINGS-001)
(+ role-as-activated-facet-ux-entry, role-spaces-ux from session start).

### DISC-008 — Host is a facet of RESPONSIBILITY [RESOLVED — owner 2026-06-14]
- **Severity:** HIGH (domain model)
- **Route:** claude-code (align human-first-model-spec / role-spaces-ux / trust-mechanism-spec §Host)
- **Finding & resolution (owner):** Host = **the person who takes responsibility for the people at
  an organised event, holding the right to do so**. Space = basis of the right, not the essence;
  essence = accepted responsibility. NOT a privilege over Teacher — an independent facet; "teacher
  opened a studio" = activated the Host facet (two parallel facets over one identity). Host = witness
  anchor (proves occurrence), never judge of the teacher↔student pair.
- **Scope of "responsibility for people" — RESOLVED → A (under PRINCIPLE-001):** the system records
  the **fact** that the host took responsibility + the stated conditions + presence (witness anchor).
  The system does NOT model or execute the host's **legal** responsibility for attendee safety/
  conduct (B) — "the system can only do what it can." Legal responsibility (incl. for staff actions,
  see DISC-011) is a separate post-MVP legal layer. Trust mechanism uses A only.
- **Action:** claude-code — align Host definition; state that Host responsibility in-product = fact
  of accepted responsibility + conditions + presence (A); legal layer (B) is post-MVP, decoupled.

### DISC-009 — Two orthogonal dimensions: FACET (trust-bearing) vs AUTHORIZATION ROLE (infra)
- **Severity:** HIGH
- **Route:** CONFIRMED against authorization-model.md → claude-code (align via DISC-011)
- **Resolution:** Dimension 1 = FACET (Student/Teacher/Host — identity, bears trust). Dimension 2 =
  AUTHORIZATION ROLE (platform operator/admin — infra rights, no trust), confirmed in
  authorization-model.md. Tenant self-config = a mode within the Host facet. Notifications/
  gamification need NO new role type: addressing by facet, configuration by authz role; system
  notifications = facts not verdicts; gamification ≠ trust.

### DISC-011 — Legacy role-as-account-type model; Studio roles DISSOLVE into facets + host-representation [RESOLVED — owner 2026-06-14]
- **Severity:** HIGH (rank-1 docs contradicted the facet identity model)
- **Route:** claude-code (rewrite authz/settings/IA to facet model) ; identity domain decision made
- **Finding:** authorization-model.md + settings-ux.md (and **both information-architecture.md files,
  S5**) encode Studio roles as account-types (StudioOwner, StudioAdmin, Instructor, Receptionist,
  Client). This is the role-as-account-type model facet-entry declared obsolete → "one source of
  truth per category" violation at identity. FOUR rank-1 docs now carry the legacy model.
- **Resolution (owner) — the legacy "Studio roles" DISSOLVE, they are not merely renamed:**
  - **Client → Student facet.** **Instructor → Teacher facet.** **StudioOwner → Host facet.**
    (identity = Dimension 1 facets).
  - **Receptionist / host staff → PHYSICAL REPRESENTATION OF THE HOST. NOT an actor, NOT a facet,
    NOT a Dimension-2 role.** A Host may use **unlimited staff** who need not be part of the product,
    bear **no personal trust responsibility** (not trust actors), and are **not direct participants**.
    When staff record presence, that is the **Host acting through its representation** — the act and
    its responsibility remain the Host's.
  - **Anti-gaming boundary (owner-confirmed, load-bearing):** host staff perform **only the Host's
    part** of the presence-key; they add **no independent confirmation** (do not witness for the
    teacher/student, do not add "votes" to the key). So a Host cannot fabricate presence by hiring
    staff — fabrication still needs the *other* real participants (teacher, student). role-in-act /
    EDGE-001 holds: the Host part is one, whoever physically performs it.
  - **Dimension 2 (real authz) remains ONLY platform-level** (PlatformOwner/Admin/Billing/Support).
    The tenant "Studio roles" are NOT reinterpreted as tenant authz-grants — they dissolve (identity→
    facet; staff→host-representation). Tenant config = a mode within the Host facet.
  - **settings-ux healthy core SURVIVES:** Account (per user) vs Studio (per tenant) split is correct
    (Account = identity-wide settings; Studio = Host-space settings). Carries INV-PAY-004 already.
    Only the role visibility table (roles-as-identity) is the legacy part to rewrite.
- **Action:** claude-code — rewrite authorization-model.md + settings-ux.md + BOTH IA docs to the
  facet model: Client/Instructor/StudioOwner → facets; Receptionist/staff → host representation;
  keep platform authz roles; keep Account/Studio settings split. Update place-schema too (DISC-015).

### DISC-015 — place-schema "Studio declares vs Practitioner expects" legacy two-actor framing + NAP-on-Tenant
- **Severity:** MED (same root as DISC-011)
- **Route:** claude-code (align to facet model)
- **Finding:** place-characteristics-schema.md frames "System matches Practitioner expectations
  against Studio declarations" as two separate actors. Under facets, Studio = Host facet,
  Practitioner = Teacher facet — possibly the **same person** (teacher in own space). host==teacher
  collapse unhandled (self-match).
  **(S5 addition)** SEO architecture-guide stores **NAP (Name/Address/Phone) on the `Tenant`
  aggregate** (Platform module). Under facets, geo/address belongs to the **Host facet** (DISC-008),
  and a solo host-person (teacher in own space) may have no separate org-Tenant. The Tenant-vs-Host-
  facet home for address is the same facet↔tenant tension — verify where address lives for a
  solo host-person vs an org-studio.
- **Action:** claude-code — reframe place-schema actors as Host-facet declares / Teacher-facet
  expects; handle host==teacher collapse; reconcile NAP/address home (Tenant vs Host facet) for the
  solo-host case. Same pass as DISC-011.

---

## S4 — Payment / place / onboarding (read 2026-06-14)

Settlement-contour design resolutions are in **settlement-and-entitlement-resolutions.md**
(TRC-DOCS-NORM-S4-001). Discrepancies found:

### DISC-014 — payment-patterns.md has NO offline mode; rent lane RESOLVED as fact-on-edge
- **Severity:** MED
- **Route:** claude-code (extend payment-patterns.md)
- **Finding:** payment-patterns.md workflow is entirely LiqPay online; owner's **offline mode**
  (cash, recorded fact) absent; only two flows named (client→studio, studio→platform).
- **Resolution (owner 2026-06-14):** rent (teacher→host) = **option C** — a recorded FACT on the
  teacher↔host edge, NOT a platform payment lane (PRINCIPLE-001: system surfaces the ordinary
  settlement, does not execute/hold it). No third INV-PAY lane needed.
- **Action:** claude-code — add to payment-patterns.md (a) offline/recorded-fact settlement mode
  (no funds moved/held), (b) the teacher→host rent as a recorded fact on the edge. Reconcile the
  "wallet" wording: internal **credit** = state/right (entitlement), NOT a money balance.

---

## S5 — Suspected duplicates / stale (read 2026-06-14)

Read: mastery-map.md, quality-evaluation-model.md, product/information-architecture.md,
ui/information-architecture.md, product/search-discovery.md, architecture/seo-geo-local-discovery-
guide.md, operations/seo-geo-discovery-guide.md.

### DISC-016 — mastery-map.md HYBRID: keep taxonomy + у-син, REMOVE Щаблі/"mastery" [RESOLVED — owner 2026-06-14]
- **Severity:** HIGH (resurrects a removed concept; carries removed kanji)
- **Route:** claude-code (split the doc) + folds into DISC-001 (Щаблі)
- **Finding:** mastery-map.md fuses two things: (1) a LIVE discipline taxonomy (5 element-cluster →
  colour, drives onboarding picker, place-schema match, all three facet feeds — place-schema refs it
  twice; a view over Довіра+repetitions, inv-4 safe); (2) RESURRECTED Щаблі ("ladder retained per
  discipline", "Учень cannot have Учень", "Наставник from учні") contradicting RES-007; plus kanji/
  у-син glyphs the product removed.
- **Resolution (owner):**
  - **KEEP the у-син taxonomy** — it groups disciplines (sets a common vector) AND gives a **graphical
    representation of a person's qualities** (colour/aura over the profile). It stays as grouping +
    qualities-view. (Kanji glyphs out of UI per product de-kanji decision; the element clustering
    logic itself survives.)
  - **REMOVE the concept of "mastery" (Щаблі)** — derive it out as deferred/deleted. The named ladder
    (Намір→Майстер) and Учень/Наставник mechanics go (RES-007; not optional). The map remains a colour
    view of qualities (saturation from Довіра, glow from repetitions) WITHOUT named mastery stages.
  - **Consequence — file is mis-named:** "mastery-map" no longer describes mastery; it is a discipline-
    taxonomy + qualities view. claude-code likely renames (e.g. discipline-taxonomy / practice-qualities-
    map); final name is owner's to approve.
- **Action:** claude-code — split: keep taxonomy + у-син grouping + qualities-colour-view (de-kanji'd);
  remove Щаблі/"mastery" naming and mechanics; rename file; update refs (place-schema, onboarding,
  human-first-model-spec §HF-7, decision-log DEC-026 annotation).

### DISC-017 — quality-evaluation-model.md is CLEAN (false alarm, cleared)
- **Severity:** none (cleared)
- **Finding:** `quality-evaluation-model.md` (TRC-GOV-004) is the spec for `flowos-github quality
  evaluate` / `release evaluate` — CI/release **quality gates** (drift, release-readiness, PR
  evidence). Does NOT evaluate participants or trust; zero contact with the Довіра mechanism.
  Name suggested "system judges"; content is pure engineering gate logic. **No discrepancy. Cleared.**

### DISC-018 — IA pair is legitimate source→translation, with a Trace-ID carry bug + legacy roles
- **Severity:** LOW (trace hygiene) + folds into DISC-011
- **Route:** claude-code (trace fix + facet alignment)
- **Finding:** NOT a duplicate. product/IA (TRC-UX-IA-001) = product IA source; ui/IA
  (TRC-UI-BLUEPRINT-001 + TRC-UX-IA-001) = UI translation ("does not replace the product IA source").
  Legitimate source→translation. Issues: (1) ui file *carries* TRC-UX-IA-001 (the collision) instead
  of referencing it; (2) both IA files saturated with legacy roles → fold into DISC-011 rewrite.
- **Action:** claude-code — fix ui file's Trace-ID ownership; include both IA files in DISC-011 rewrite.

### DISC-019 — discovery ×3 / seo ×2 are a legitimate requirements→implementation→tactics split (NOT duplicates)
- **Severity:** none (cleared) — minor trace note
- **Finding:** three discovery docs are three LAYERS, not duplicates:
  - `product/search-discovery.md` (TRC-PRODUCT-SEARCH-001) = **requirements** (what must be SEO/GEO-ready).
  - `architecture/seo-geo-local-discovery-guide.md` (TRC-SEO-001) = **implementation** (JsonLdSchemas.cs,
    SitemapEndpoints.cs, NAP on Tenant, code paths).
  - `operations/seo-geo-discovery-guide.md` (TRC-DISCOVERY-SEO-001) = **tactics/reference** (SEO vs
    GEO-AI vs Local-Geo, priorities, measurement). Different categories, different carriers, mutual
    refs present. Same healthy source→translation pattern as the IA pair. **Not a violation; keep.**
  - **Positive note:** the operations guide is correctly **practitioner-first** ("a teacher works across
    several studios… lists studios they teach at, each with its own address; does NOT fake a single
    address") and correctly separates external Google reviews from internal Довіра ("don't conflate
    them"). The discovery layer is conceptually cleaner than authz/settings/IA — written post-facet.
- **Action:** none required. Optional trace-hygiene: the three share the topic but have distinct Trace
  IDs (correct); just ensure cross-refs stay. NAP-on-Tenant point captured in DISC-015.

---

## S6 / remaining (low priority — not blocking; hypothesis: legitimate splits)
- **domain/ vs domains/** — likely legitimate (DDD core vs separate domain models gamification/shop).
  Confirm convention when convenient; low priority, not load-bearing.
- **settings-ux UI cluster** (design-system, component-catalog, privacy-consent-legal-ux,
  data-access-patterns, frontend-architecture) — dup-check, low priority.
- Pattern observed across S5: suspected "duplicates" are repeatedly legitimate source→translation or
  layer splits (IA pair, discovery trio). The real systemic issue is NOT duplication — it is the
  **legacy role-as-account-type model (DISC-011)** spread across authz/settings/place/IA, and the
  **Щаблі residue (DISC-001/016)**. Those two are the substantive cleanup; the rest is hygiene.

---

## NORMALIZATION STATUS (end of session 2026-06-14)
- **S1–S5 complete.** S6 remainder is low-priority hygiene.
- **DISC-001..019 logged.** Cleared as non-issues: DISC-017 (quality-eval), DISC-019 (discovery).
- **Owner-resolved:** DISC-008, DISC-011, DISC-014, DISC-016 + PRINCIPLE-001, RES-S4-1..4.
- **Two substantive cleanup themes** (the real work):
  1. **Legacy role model (DISC-011)** — dissolve Studio roles → facets + host-representation across
     authorization-model, settings-ux, place-schema, both IA docs. (claude-code; identity decided.)
  2. **Щаблі residue (DISC-001 + DISC-016)** — remove from mastery-map (claude-code) and from the
     constitutional layer (governance/quorum); replace weight-governance trigger with participant poll.
- **Governance-routed (quorum, never silent):** DISC-001 (constitution III-B.2, constitution-governance
  Expansion, trust-economy §Щаблі).
- **Owner action items still open:** record G0 go/no-go in market-thesis.md; approve mastery-map rename;
  confirm entitlement maps to existing Memberships + Payments-internal-credit (not a new wallet).
- **Next:** assemble the Claude Code cleanup prompt from this register + settlement-resolutions, OR
  return to product design (M7 territory: student feed / presence / relationship graph).
