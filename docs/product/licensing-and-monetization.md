# Licensing and Monetization

Trace ID: TRC-PRODUCT-LICENSING-001


## Purpose

Define a long-term commercial strategy for FlowOS that supports community adoption, self-hosting, SaaS evolution, and sustainable business growth.

---

## Goals

FlowOS monetization and licensing model must:
- allow community adoption
- support self-hosting
- support future SaaS offerings
- support commercial sustainability
- avoid vendor lock-in
- support future enterprise customers
- avoid overcomplicating MVP

---

## 1-15. Licensing strategy, product editions, SaaS offering, pricing (superseded)

Moved out of this repository (#4873) — superseded pre-open-core commercial strategy, kept in
the private flowos-marketing repo (`01-strategy/licensing-and-monetization-superseded.md`).
Superseded by §16-18 below, which are load-bearing for the kernel/Pro boundary and stay here.

---


## 16. Practitioner-First Freemium Layer

*Added post-pivot. See TRC-VISION-001, TRC-TRUST-ECONOMY-001, TRC-CONSTITUTION-001.*

The former §3 Product Editions (superseded, moved to the private flowos-marketing repo, #4873)
were studio-centric: they assumed a tenant (studio) is the primary paying customer. The
practitioner-first pivot adds a parallel tier structure whose primary actor is the individual
practitioner — independent of any studio.

### The free tier is the trust-building layer

A practitioner can use FlowOS for free, indefinitely, without a studio relationship.
The free tier is not a trial. It is the foundation of the Довіра flywheel:

| Free (Practitioner Kernel) | What it provides |
|---|---|
| PractitionerProfile | Portable professional identity, platform-scoped |
| PublicPage | Bookable public page under the practitioner's brand |
| ClientBase | Full client list, owned by the practitioner |
| Довіра ledger | Acts recorded, reputation built (constancy measured — no tier ladder) |
| Basic scheduling | Session publication, availability windows |
| Basic notifications | Booking confirmations, reminders |

These tools are open-source (Apache 2.0) and free to use hosted or self-hosted.
This is a constitutional commitment (TRC-CONSTITUTION-001 §II.5) — the kernel
will never be made proprietary or paywalled.

### The paid tier is the organisational collaboration layer

Money enters when a practitioner wants to collaborate with studios at scale,
or when a studio wants to attract and manage multiple practitioners:

| Paid features | Who pays | Why |
|---|---|---|
| StudioCollaboration tools | Studio (former tenant-plan §3, superseded/moved #4873) | Managing multiple practitioners, schedules, spaces |
| Multi-practitioner scheduling | Studio | Coordination across practitioners and rooms |
| Advanced analytics | Studio or Practitioner | Business insights beyond personal practice |
| White-label / custom domain | Studio | Brand separation from FlowOS |
| Priority support | Either | SLA-grade response |

A practitioner who works independently — with their own clients, outside any
studio relationship — never needs to pay. Their value is in their Довіра, not in
their subscription.

### The flywheel

```
Practitioner joins free
    → builds Довіра through acts (free tools)
    → attracts students → attracts studio collaboration requests
    → studio activates paid plan to manage collaboration
    → practitioner may optionally upgrade for advanced personal tooling
    → high-Довіра practitioners attract high-Довіра studios
    → self-reinforcing loop
```

The practitioner's free tier is the engine that drives studio revenue.
Studios pay because high-trust practitioners chose to work with them —
and those practitioners chose FlowOS because it never extracted from them.

### Revenue model constraint (constitutional)

FlowOS earns a flat fee for organisational tooling. It never earns a percentage
of practitioner revenue. It never sells trust signals. It never charges for
Довіра accumulation. These are Article II commitments in TRC-CONSTITUTION-001.

See `product/product-constitution.md` for the full set of unconditional constraints
that govern all future monetisation decisions.

---

## 17. Open Core Architecture (TRC-OPEN-CORE-RES-001/002 — Decided in principle)

### Kernel/Pro boundary — GitLab-style mono-repo

The kernel/Pro boundary is drawn GitLab-style:

- **One repository.**
- **Kernel = Apache 2.0**, open forever (constitution II.5 — irreversible).
- **Pro/commercial code isolated in a dedicated directory** (e.g. `pro/`) under a
  **separate commercial license**. The license boundary runs by directory, not by
  repository. Each file/area knows its license; the boundary is explicit and visible.

Rejected alternatives:
- All Apache, monetise only by hosting/service: rejected — owner wants part of the code
  protected.
- Open kernel + Pro as separate codebases/repos: **deferred, not rejected** — the clean
  end-state, but engineering cost (stable kernel↔module API, separate builds) is
  premature before release / before a real fork threat. Migration path preserved because
  the modular monolith already has strict module boundaries.
- Source-available Pro (BSL) in one tree: rejected — "visible but forbidden" signal is
  corrosive for a trust product; mixed licenses in one tree legally murky; the former §1
  (superseded/moved #4873) already rejects BSL complexity.

**Engineering requirements:**
- Pro directory with its own LICENSE; build/packaging must keep the Apache kernel
  installable and runnable WITHOUT the Pro directory (kernel is independently complete
  — free tier is permanent and whole per constitution).
- The kernel must be genuinely usable standalone (practitioner free tier, §16) — the
  Pro directory is additive, never required for the kernel to function.
- **Feature flags (former §9, superseded/moved #4873) are packaging/rollout controls, NOT the license boundary.**
  The directory + license is the legal boundary; flags are runtime toggles. A flag does
  not protect code; the directory license does.

Guard against scope-creep: the more is hidden in the Pro directory, the less power is
returned (market-thesis). The "what is in the kernel" line does not move.

### Constitutional CLA — variant В (rights collected, bound by the constitution)

A Contributor License Agreement is adopted, in the **constitutional variant (В)**:
contributors grant rights, BUT the agreement binds those rights to the constitution.

The CLA must guarantee:
- A contribution to the kernel stays open forever (Apache 2.0, constitution II.5) —
  the contributor's open code can never be closed or made proprietary.
- Collected rights may be used only within the constitution, and **transferred only to
  the community civic organisation** (the deferred governance transfer) — never sold to
  a corporation, never used to betray Article II.
- Contributor retains attribution; the grant is to "the project that is bound to pass
  to the community," not to an owner who may capture it.

Rejected alternatives:
- Classic corporate CLA (broad grant incl. right to relicense proprietary): rejected —
  toxic for a trust/return-power project.
- DCO (Developer Certificate of Origin): rejected as sufficient — respectful and light,
  but does NOT collect rights, so the governance transfer remains impossible.

**Why the CLA must be adopted before the first external contribution:** rights must be
collected from the start. With hundreds of contributors under no CLA, relicensing or
transfer later becomes physically impossible (some unreachable, some refuse). "CLA later"
(former §13 original text, superseded/moved #4873) conflicts with the intent to transfer power. Even though the
governance transfer is deferred, the right to make it must be secured from day one.

**Open sub-question (lawyer required before first external contribution):**
The civic-organisation recipient of the rights transfer is deferred (post-MVP). Two options:
- (a) Constitutional CLA now, naming "a civic organisation to be established" —
  safer if a future-entity clause is enforceable under Ukrainian law.
- (b) DCO bridge now → constitutional CLA when the entity is registered — reopens the
  irreversibility risk for contributions made during the bridge period.
This is a lawyer call (open-source + Ukrainian civic-organisation law — не стандартний
шаблон, потрібен юрист).

### Status
Both decisions are **Decided in principle**. CLA instrument requires lawyer drafting
before being put into effect. Open sub-question above deferred to lawyer.

---

## 18. Free/Pro boundary — two axes: function ("right to gather") and capacity

*Added 2026-06 (interview task — answers "Pro vs free" question). Refines §16's
actor-based split (practitioner free / studio paid) with two sharper criteria: a
function axis and a capacity axis. Where §16 and this section seem to differ, this
section governs the principle; §16's feature placement is realigned under it.*

The free/Pro line is drawn by **two orthogonal axes** — and both are needed. Function
decides the *class* of a feature; capacity decides the *threshold* within the free class.

### Axis 1 — Function: "right to gather" vs "relief of operational pain"

Drawn by **what the feature is, not by who you are**:

- **Free = the right to gather and transmit knowledge within a circle of trust.**
  The minimum that lets, today, a host/studio organise sessions and present itself, and
  a practitioner promote themselves and interact with hosts/studios/students. This is the
  *right to organise / transmit / receive knowledge* — and it is free because charging for
  it would be rent on the right to work (Article II), not a fee for added value.

- **Pro = relief of operational pain beyond that right.**
  Automation, accounting, scale tooling, and functions taken on *beyond one's natural
  role* (e.g. a practitioner taking host functions without premises). This is added value
  over and above the right to gather — legitimately paid, because it is amplification, not
  access.

Same "return of power vs amplification" line as §16 (and the owner's private funding-thesis material, #4873) — stated through
*what a person needs to begin*, which is the more usable test.

**What is FREE (the right to gather):**
- **Practitioner:** promote self, be discoverable, interact with hosts/studios/students,
  manual client list, basic scheduling/notifications, Довіра. (Already §16 kernel.)
- **Host/studio:** the minimum to *organise sessions and present themselves* — present the
  space and self (public surface, content hub / announcements); keep and **manually
  administer** a base needed to run sessions; basic interaction to make sessions happen.
  > This **refines §16**: §16 placed studio/collaboration tooling wholly in paid. Under
  > the function criterion, the *manual right to organise* (present self, keep a base, run
  > a session) is free even for a host — that is the right to gather, returned to them too.
  > Only the **automation** of that organising is Pro.

**What is PRO (relief of operational pain):**
- **Host/studio:** automation of administration, **accounting/bookkeeping**, automated
  scheduling across many practitioners/rooms, integrations, analytics — tools that solve
  the pain of running *at scale*, not the right to run at all.
- **Practitioner:** taking on **host functions without premises**; advanced personal
  tooling beyond the kernel.
- **Both:** white-label / custom domain, priority support, advanced analytics (as §16).

### Settling the hardest case on this axis: taking money (DEC-082 2026-08-18, REVERSED 2026-08-23 — see DEC-093)

The axis above was written without answering whether **receiving a payment online** is
"the right to gather" or "relief of operational pain". #4163 was raised because the
answer was load-bearing and the docs only covered bookkeeping automation on top of a
payment, never the payment RAIL itself. Owner ruling (Danylo): **the rail is free; the
automation over it is Pro.**

> **The allocation below was reversed before it was ever built.** DEC-082 (2026-08-18) selected
> variant B — the online rail is free. On **2026-08-23** the owner ruled the other way on the #4337 PR,
> and DEC-093 records the result: the one paid subscription is what **unlocks online payments**
> (LiqPay / Monobank connect). The table therefore reads as it does *today*, not as DEC-082 left it.
> DEC-082's two **guards** were not reversed and are restated below, because they are what makes the
> current allocation constitutional at all.

| | Today (owner ruling 2026-08-23, #4337 / DEC-093) | As DEC-082 had it (superseded) |
|---|---|---|
| **Free** | Cash · **PrivatBank «Термінал»** (a card handed over at the desk — `PaymentProviderRail.IsOnline` is false for it) · manual record-a-payment | Cash · POS terminal · manual record-a-payment · taking money online through **one** provider |
| **Paid** | **Connecting any ONLINE payment rail** — checkout, provider webhook, payment recorded · automated reconciliation · accounting/bookkeeping and exports · refund and dispute workflow | Automated reconciliation · accounting/bookkeeping and exports · **multiple** providers · refund and dispute workflow |

**The line the owner drew is «is the payer in the room?»** — what the paid tier prices is accepting
money from someone who is not present. That is why a card terminal at the desk stays free while an
online checkout does not: the terminal is «Оплата в студії» in plastic instead of cash, and gating it
would charge for the thing the free plan is defined by.

**DEC-082's argument for the free rail is kept here, unedited in substance, because it lost on a
judgement call and not on a mistake** — it is the intuitive reading, it will be proposed again, and
whoever proposes it should meet the counter-argument rather than rediscover the whole debate. It ran:
the automation inside an online payment is the *reconciliation*, which this section already places in
Pro; the rail itself is a way to **receive** money, the practitioner's core economic act rather than
the organising of it; and the Telegram precedent points the same way, since there the manual *channel*
is free and the orchestration over it is Pro.

**What the owner weighed against it on 2026-08-23:** provider integrations are real, continuing
engineering cost; the `Payment.Accepted` seam already separates a host-confirmed manual payment from
an online checkout, so gating there formalises an existing cut rather than inventing one; and the free
plan is not reduced to cash — a **card terminal at the desk stays free**, which is the concrete
objection DEC-082 raised ("the free tier can only be paid in cash") answered directly rather than
overruled.

**The two guards survive the reversal, and they are what keep the current allocation constitutional.**
DEC-082 wrote them for a world where the rail was free; they bind harder now that it is not:

1. **Any fee touching online payments is a flat subscription charge — never a percentage of
   transaction volume** (Article II.3, "permanently"). This is the guard that matters most, because a
   flat fee is constitutional on its face while a volume cut is not, and the difference between them
   is invisible in a pricing page that quotes only a monthly number. Held today: DEC-093 prices one
   subscription at a flat 500 ₴/month and takes no share of anything.
2. **The free cash / terminal / manual path must not be degraded, slowed, or made harder to reach in
   order to push conversion** (Article II.6, dark patterns). If a change makes the free path worse and
   the paid path better at the same time, that is the pattern this guard names, whatever the intent
   behind it.

Engineering consequence, measured 2026-08-31: LiqPay and Monobank stay in the kernel
(`src/Modules/Payments/**`) — the **licence** boundary did not move. What moved is the **entitlement**
boundary: `PaymentProviderConnectionsClient.ConnectAsync` refuses a non-Pro subject for any provider
whose rail `IsOnline()`, returning `platform.pro_required`. `RotateAsync` and `DisconnectAsync` are
deliberately **not** gated — a downgraded studio must always be able to rotate a leaked secret and to
disconnect (`packaging-pricing-entitlement-ux.md`: a downgrade never destroys data and never traps the
tenant). Full derivation in `docs/architecture/domain/open-core-boundary-blueprint.md` §7.3; the
options considered, and the case for the one that was first selected and then reversed, in
`docs/domain/decision-log.md` DEC-082 and DEC-093.

### Axis 2 — Capacity: free right comes with base capacity; Pro extends it

The right to gather is free, but it comes with a **base capacity** (compute / traffic /
storage the operation consumes). Pro **extends the capacity**. This is the cleaner answer
to the blur in Axis 1 ("manual base" vs "automated base"): it is not only *what* you do,
but *how much* — a base is free up to N records / X traffic, beyond which Pro extends it.
This shares operational-serving cost with the host/studio as their usage grows — fair,
because they are then consuming real resource, not paying for the right.

Already anticipated in this doc's former §7 ("hybrid: base plan + usage bands —
bookings/notifications/storage") and §10 (storage, automation runs, notifications as
metrics) — both superseded/moved to the private flowos-marketing repo, #4873. This section
elevates usage-bands to a **named free/Pro axis**, not just a pricing band.

**Three guards on the capacity axis (must hold when concrete thresholds are set):**

1. **Do not penalise growth (protects the north-star).** The north-star is teacher
   retention at 12 months. If a practitioner grows (more students → more traffic) and hits
   a paywall *exactly when they take off*, the product punishes success and a capacity wall
   becomes technical rent — striking the very metric of success. Base capacity must cover
   "the practitioner has formed and is growing"; the paid threshold sits where it is
   "already a sustained business," not "still growing."

2. **Bill in domain units, not raw compute.** A user does not think in "traffic"; they
   think in students / sessions / content. Capacity is *expressed* to the user in domain
   units (active clients, sessions per month, content volume); compute/traffic stays the
   internal reason, never the user-facing meter.

3. **Both axes are needed — do not collapse to one.** Some things are Pro by *function*
   regardless of volume (bookkeeping, white-label — a different class, not "more
   capacity"). Some are Pro by *capacity* (the base is free up to N, then extends).
   Function sets the class; capacity sets the threshold inside the free class. Choosing one
   axis only would misplace features.

### The boundary tension to resolve later (named, not hidden)

Per-feature placement on both axes must be drawn when features are specified — guarded
against scope-creep in both directions (don't paywall the right to gather; don't give away
the automation/capacity that funds the project). This is the §17 scope-creep guard applied
to the free/Pro line. The principle is fixed here; the exact numbers (N records, X
traffic, which features are function-Pro) are for feature specification.

### Why this serves both adoption and the mission

- **Adoption (the host's reason to switch):** even a host gets the *right to organise* for
  free — including what they currently pay other SaaS for at the basic level (present self,
  keep a base, run sessions), within a base capacity. The switch argument is concrete, not
  ideological: "what you pay for basically, here is the free right to gather." Automation,
  accounting, and capacity beyond the base are where they pay — real added value, not rent.
- **Mission:** the right to gather and transmit in a circle of trust is never paywalled
  (Article II) — for practitioner *and* host, within a base capacity sized not to penalise
  growth. Money enters only for relief of operational pain (amplification) and for resource
  consumed at scale (capacity) — never for access. The constitution holds.
