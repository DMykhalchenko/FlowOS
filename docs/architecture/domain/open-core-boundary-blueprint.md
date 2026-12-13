# Open-Core Boundary Blueprint — kernel/Pro line + per-layer licensing

Trace ID: TRC-OPEN-CORE-BOUNDARY-001
Parent epic: #1080 (M8 GAP-6 — Open Core & Legal Contour)
Issue: #1305
Related:
- TRC-OPEN-CORE-RES-001 (was `_archive/product/open-core-resolution-kernel-boundary.md`, deleted in #4348, recoverable via `git log`) — the settled structural decision this blueprint formalizes.
- TRC-PRODUCT-LICENSING-001 (`docs/product/licensing-and-monetization.md`) — §16/§18 free-vs-paid boundary, §17 open-core structure, §9 feature flags.
- TRC-CONSTITUTION-001 (`docs/product/product-constitution.md`) — Article II.5 (kernel permanently open).
- TRC-PRACTITIONER-FIRST-001 (`docs/architecture/domain/practitioner-first-blueprint.md`) — the practitioner kernel this boundary protects.
- `docs/architecture/module-boundaries.md` — the module map the Pro directory extends.
- `docs/architecture/extensibility.md`, `docs/architecture/capability-catalog-and-extensions.md` — the extension mechanism `pro/` uses.

Status: **Authored (synthesis).** Structural half settled (TRC-OPEN-CORE-RES-001); this blueprint formalizes it and derives the engineering boundary. Product-strategy decisions that remain open are flagged in [§7 Open decisions](#7-open-decisions-owner-ratification-required) — not invented here.

---

## Purpose

Answer the questions that block the `pro/` directory, per-layer licensing, and the
kernel-isolation architecture test (#1306):

1. **Where is the kernel/Pro boundary drawn** — and on what axis?
2. **How is it licensed** per layer?
3. **How does the kernel build and run without Pro?**
4. **How does `pro/` extend the kernel** without the kernel ever referencing it?

It does **not** re-decide the structural model (settled in TRC-OPEN-CORE-RES-001) or
the free-vs-paid principle (settled in licensing §16/§18). It reconciles them into one
architecture-facing boundary and names what is still an owner decision.

---

## 1. Structural model (settled — TRC-OPEN-CORE-RES-001 / licensing §17)

The boundary is **GitLab-style**:

- **One repository.**
- **Kernel = Apache 2.0**, open forever — irreversible per Constitution II.5. The "what
  is in the kernel" line is the act of returning power (market-thesis); it must not
  creep. **The more is hidden, the less power is returned** — bias every ambiguous call
  toward the kernel.
- **Pro/commercial code isolated in a dedicated top-level directory** under a **separate
  commercial license**. The license boundary runs by **directory**, not by repository
  and not by feature flag.
- **Kernel is independently complete**: it builds, installs, and runs with the Pro
  directory absent. The free tier is permanent and whole (Constitution II.5).

Rejected alternatives (TRC-OPEN-CORE-RES-001): all-Apache-monetise-by-hosting-only (owner
wants part of the code protected); source-available/BSL in one tree ("visible but
forbidden" is corrosive for a trust product); separate Pro repos now (the clean
end-state, but premature — deferred until a real fork threat, migration path preserved
by the modular monolith's strict boundaries).

**Directory name:** recommend **`pro/`** (clear intent; GitLab's `ee/` is
enterprise-edition-specific jargon). Final name is an owner call — see §7.

---

## 2. The boundary axis (settled — licensing §18 governs §16)

**The kernel/Pro line is functional and capacity-based, NOT modular.** A module is not
"kernel" or "Pro" as a whole — the cut runs *within* a capability by two axes (licensing
§18, which governs where it differs from §16):

### Axis 1 — Function: manual right (free) vs automation (Pro)

The free right is **"to gather and transmit knowledge within a circle of trust."** This
extends to **hosts and studios too**, not only solo practitioners: the *manual* act of
presenting yourself, keeping a base, and running a session is free. **Pro is the relief
of operational pain** — the *automation* of organizing.

| Free (kernel — manual right) | Pro (commercial — automation / pain relief) |
|---|---|
| PractitionerProfile — portable platform-scoped identity | StudioCollaboration automation / multi-practitioner tooling |
| PublicPage — bookable page under the practitioner's brand | Automated cross-room / multi-practitioner scheduling |
| ClientBase — the full client list, owned by the practitioner | Accounting / bookkeeping automation |
| Довіра ledger — acts recorded, reputation built (no tier ladder) | Advanced analytics (studio or practitioner) |
| Basic scheduling — session publication, availability windows | White-label / custom domain |
| Basic notifications — booking confirmations, reminders | External integrations at scale (Google/Meta/etc.) |
| Manual self-presentation, base admin, running a session (host too) | AI Assistant / automation; practitioner acting as host without premises; priority support |

### Axis 2 — Capacity: base (free) vs extension (Pro)

The free right carries a **base capacity** (N records / X traffic — thresholds TBD, §7).
Pro **extends** capacity. Guardrails (§18):

- **Do not penalize growth** — north-star is 12-month teacher retention; a thriving free
  practitioner must not be forced to pay to keep working.
- **Bill in domain units** (clients, sessions, studios), never raw compute.
- **Both axes hold**: function sets the *class* (free vs Pro), capacity sets the
  *threshold* within the free class.

**Constitutional constraints on monetization (Article II / §16):** a flat fee for
organisational tooling only — **never** a percentage of practitioner revenue, **never**
selling trust signals, **never** charging for Довіра accumulation.

---

## 3. Mapping the functional boundary onto the directory (engineering)

Because the cut is functional, most **modules live in the kernel**; the Pro directory
holds the **automation and capacity-extension slices** those modules' manual/base
capabilities do not include.

- **Kernel** (`src/Modules/**`, `src/BuildingBlocks/**`, `src/Web/**` composition):
  every module's *manual, base-capacity* capability. The kernel is a complete,
  runnable product on its own.
- **Pro** (`pro/**`): automation layers, enterprise/scale features, and capacity
  extensions — e.g. `pro/Modules/Scheduling` (automated cross-room scheduling atop the
  kernel's manual scheduling), `pro/Analytics`, `pro/Integrations` (at-scale connectors),
  `pro/WhiteLabel`. Pro slices are **additive**: they subscribe to kernel domain events
  and call kernel published contracts, exactly like a sibling module — never the reverse.
- **`DeveloperPlatform` is kernel, not Pro** (DEC-367, owner ruling 2026-09-30) — the one case that
  reads like it belongs in `pro/` and does not. The public third-party-app surface (API + webhooks,
  ADR-0021) looks like an "external integration", which §2's Function axis otherwise places in `pro/`;
  but it is the *base, manual-right* capability — the open platform's own published seams — not the
  at-scale automation `pro/Integrations` sells. It lives under `src/Modules/DeveloperPlatform/`,
  **Apache-2.0**, every file carrying `SPDX-License-Identifier: Apache-2.0`. Its domain model is
  `developer-platform-blueprint.md`; installs are available on both Free and Pro tiers.

**Ukrainian-market slices (#12542, 2026-12-10).** The adapters for Ukrainian providers stay in the
kernel; what `pro/` will hold above them is named here, so the first Pro code has a home that
was agreed before it was written. Nothing moves today: measured on `main` 2026-12-10, `pro/` holds
only `LICENSE` and `README.md`, and none of the slices below has code yet.

| Slice | What it will hold | Stays in the kernel |
|---|---|---|
| `pro/Payments` | automation above a payment rail: reconciliation, accounting exports, refund and dispute workflow, multiple providers (owner, 2026-12-10, confirming DEC-093) | the rail adapters (`src/Modules/Payments/**`: LiqPay, Monobank, the PrivatBank terminal), checkout, the provider webhook, manual record-a-payment. Online payment connection is a paid feature of the hosted service; the adapter code is open and free for self-hosting. On the hosted service the Pro entitlement gates it (`IProEntitlementQuery`) |
| `pro/Integrations/Fiscal` | fiscal receipts through a software cash register (ПРРО) | nothing exists yet; a provider adapter, when written, is kernel by the same rule as the payment rails |
| `pro/Messaging` | multi-channel orchestration, message sequences, schedules (owner, 2026-12-10) | the messages an act needs — confirm, remind, cancel — over every channel, Telegram included (`src/Modules/Telegram/**`) |

**The one hard rule (enforced by the #1306 architecture test):** **kernel code must never
reference `pro/`.** `pro/ → kernel` is allowed (same direction as
`Infrastructure → Application → Domain`); `kernel → pro/` is forbidden. This is the same
"no cross-module references except through events/contracts" invariant the modular
monolith already enforces (`ProjectDependencyRulesTests`), extended to the license
boundary. It is what keeps the kernel runnable with `pro/` absent and preserves the
migration path to separate Pro repos.

**Extension mechanism** (see `extensibility.md`, `capability-catalog-and-extensions.md`):
`pro/` extends the kernel only through the kernel's published seams — domain events,
application query/command contracts, and the capability catalog's extension points. No
new coupling is introduced by open-core; it reuses the module-boundary contract model.

---

## 4. Licensing per layer

| Layer | License | Rule |
|---|---|---|
| `src/**` (kernel — all modules, BuildingBlocks, Web host) | **Apache 2.0** | Open forever, irreversible (Constitution II.5). |
| `pro/**` | **Commercial** (separate `pro/LICENSE`) | Directory-scoped; the license boundary. |

- Each file/area knows its license; the boundary is explicit and visible. **Mechanism settled by
  DEC-083 (#4181):** every authored source file under a licensed tree carries a one-line
  `SPDX-License-Identifier` — `Apache-2.0` in `src/**`, `LicenseRef-FlowOS-Pro` in `pro/**` — alongside
  the per-directory `LICENSE`. The identifier exists to make one thing checkable: *a file's identifier
  must equal the license of the directory it sits in*, enforced by `LicenseHeaderBoundaryGuardTests`
  (tests/Architecture) on every gate. So a file moved across this line fails the build until the change
  of license is stated in the diff — the license half of the same boundary the #1306 reference rule
  guards structurally. Apply with `pwsh ./scripts/tooling/license-headers.ps1`.
- **Feature flags are NOT the license boundary** (§9/§17). `Microsoft.FeatureManagement`
  flags are runtime packaging/rollout toggles (per-tenant activation, beta cohorts,
  plan-gating, kill switches) — a flag does not protect code; the directory license does.
  A Pro capability may *also* be flag-gated for rollout, but its protection is its
  location in `pro/`, not the flag.

---

## 5. Kernel-standalone guarantee

The kernel must build, migrate, and run with `pro/` deleted:

- No `src/**` project references a `pro/**` project (architecture test — #1306).
- The Web composition root wires Pro services only when the Pro directory is present
  (conditional registration), so an Apache-only checkout starts and serves the full free
  tier.
- Every free-tier capability in §2's left column is satisfied entirely by `src/**`.

This is the operational proof of Constitution II.5 — "free tier is permanent and whole."

---

## 6. Reconciliation with prior licensing text

- **§16 (practitioner-first freemium)** is canonical; **§18 governs** where it refines
  §16 (the function+capacity axes above supersede any purely role-based reading of §16).
- **§3–5 (Community → Studio → Professional → Enterprise editions)** are **superseded**
  (the doc already carries a "(superseded)" banner) — retained for history only. Their
  4-edition ladder is replaced by the function/capacity boundary.
- **§15 "Final Recommendation" is stale** (still describes the superseded editions with
  no §16/§18 pivot) — flag for a licensing-doc cleanup pass (not this blueprint's scope).
- **§5/§8 tenant-plan tables predate the pivot** and are not reconciled — same cleanup.
- No stale "Щаблі" reference remains; Довіра is explicitly "constancy measured — no tier
  ladder."

---

## 7. Open decisions (owner ratification required)

These are **product-strategy calls, not architecture** — surfaced, not invented.

**One of them is now closed, and closed the OPPOSITE way from how it was first ratified:**
item 3's *Payments / taking money* case was ratified 2026-08-18 (#4163, DEC-082) as
"the rail is free", then **reversed on 2026-08-23** by an owner ruling on the #4337 PR,
recorded in DEC-093. Connecting an **online** rail is what the one paid subscription
unlocks. Both readings are kept below, marked, rather than the losing one deleted: the
free-rail argument is the intuitive one and will be proposed again, and the three sibling
cases in the same item are still open and are decided by the same test.

1. **Pro directory name** — recommend `pro/`; owner confirms (`pro/` vs `ee/` vs other).
2. **Base-capacity thresholds (Axis 2)** — the concrete free-tier limits in domain units
   (N clients, N sessions/month, N studios, X public-page traffic). Must honor "don't
   penalize growth." Values are a pricing decision — owner/product owns them.
3. **Ambiguous capabilities on the function axis** — confirm the free/Pro side for the
   genuinely borderline cases:
   - **Payments / taking money — SETTLED, but not as first ratified. Current rule
     (owner ruling 2026-08-23 on the #4337 PR, recorded in DEC-093): connecting an
     ONLINE payment rail is what the one paid subscription unlocks.** Free: cash, manual
     record-a-payment, and a PrivatBank «Термінал» — a card handed over at the desk,
     for which `PaymentProviderRail.IsOnline` is false. Paid: creating an online
     checkout and receiving the provider webhook, plus everything above the rail —
     automated reconciliation, accounting/bookkeeping and exports, refund/dispute
     workflow. The line is «is the payer in the room?».
     **Owner, 2026-12-10 (DEC-093 confirmed):** online payment connection is a paid feature of the
     hosted service; the adapter code is open and free for self-hosting.
     > *Superseded reading, kept because it is the intuitive one:* DEC-082 (#4163,
     > 2026-08-18) ratified the rail as **free** — cash, POS, manual record *and* taking
     > money online through **one** provider — with Pro beginning at reconciliation and
     > multiple providers. Its two guards were **not** reversed and still bind: any fee
     > touching online payments is a flat subscription charge and never a percentage of
     > volume (Article II.3), and the free path must not be degraded to push conversion
     > (Article II.6).

     This item previously said only "manual record-a-payment = free; automated
     bookkeeping = Pro" and left the rail itself unaddressed, which is the gap #4163 was
     raised to close. It is closed **against** gating the rail, on three grounds:

     1. **Axis 1 puts the rail on the free side.** The automation in an online payment
        is the reconciliation — which this same line already assigns to Pro. The rail is
        a *way to receive money*, the digital equivalent of holding out a card terminal;
        it is the practitioner's core economic act, not the organising of it.
     2. **The Telegram precedent argues the same way, not the other.** There, the manual
        *channel* is free and the automated orchestration over it is Pro. Applied
        consistently, the payment *channel* is free and the orchestration over it is Pro.
        Reading that precedent as "integration = Pro" inverts which half it puts where.
     3. **Article II.3 in spirit, not only in letter.** A flat fee for the rail would be
        constitutional on its face, but its value to the practitioner would scale with
        how much they take online — a percentage cut in everything but the accounting,
        on a right the Preamble/Article III specifically refuse to charge rent for. And
        in practice "free tier can only be paid in cash" is a degradation of the free
        right, not a withheld automation.

     Binding consequences, both testable:
     - **Any Pro fee touching online payments is a flat subscription charge, never a
       percentage of transaction volume** (Article II.3, "permanently").
     - **The free cash/POS/online path must not be degraded, slowed, or made harder to
       reach in order to push conversion** (Article II.6, dark patterns).

     Implementation: nothing needs gating today — LiqPay/Monobank stay in kernel
     (`src/Modules/Payments/**`) where they already are, so neither path (A) nor path (B)
     of #4163 is exercised on existing code. The *Pro* half does not exist yet; when it
     is built it belongs in `pro/` per §3, which keeps the kernel runnable without it.
     Note for whoever writes it: the Pro gate is **already live** — `IProEntitlementQuery`
     → `Subscription.GrantsPro` gates Shop (#3181) and Achievements (#3182) across seven
     call sites — so this would not be a first-of-its-kind mechanism. (#4163's body said
     it would be; that claim was measured wrong, because the gate does not read the
     `SubscriptionPlan.Pro` enum the search was for.)
   - **Memberships:** issuing/holding a membership = free; automated usage-metering /
     recurring-billing automation = Pro. (Confirm.)
   - **Telegram / channels:** the messages the act needs (confirm, remind, cancel) = free,
     in the kernel; multi-channel orchestration, sequences and schedules = Pro, in
     `pro/Messaging` (owner, 2026-12-10).
   - **ContentHub:** the practitioner's own pages/announcements = free (manual
     self-presentation, §18 Axis 1); templated/multi-site/automated content = Pro. (Confirm.)
4. **CLA** — the predicate for the deferred governance transfer; still open and is the
   **next Open Core node** (issue #1308 / TRC — not this blueprint). Rights must be
   collected from the first external contribution.

---

## 8. Scope boundary (what this blueprint unblocks vs defers)

**Unblocks now:**
- #1306 — the `pro/` directory + commercial `LICENSE` + the `kernel → pro` non-reference
  architecture test (this blueprint defines the rule the test enforces: §3, §5).

**Explicitly deferred (separate nodes):**
- #1308 — constitutional CLA: dropped, contributions come under DCO with no CLA (DEC-437).
- #1307 — governance-transfer maturity trigger.
- Licensing-doc cleanup pass (§15/§5/§8 stale tables) — a docs task, not architecture.
- Promotion to separate Pro repos (option B) — only IF/WHEN a fork threat materializes;
  the migration path is preserved by the modular monolith.

---

## Net

Kernel/Pro boundary = **GitLab-style mono-repo, directory-scoped Pro license, Apache
kernel runnable standalone**, with the line drawn by **function (manual = free, automation
= Pro) and capacity (base = free, extension = Pro)** — not by module. Kernel never
references `pro/`; `pro/` extends the kernel only through published events/contracts. The
structural half of GAP-6 is formalized; the next node is the **CLA** (#1308).
