# FlowOS — Platform Vision

Trace ID: TRC-VISION-001
Related: #163, #164, #326

> **Framing note (#3976):** the one-line positioning below predates
> `docs/product/target-audience.md`, which explicitly rejects a profession-based audience
> ("movement teachers") in favour of one defined by a *stance toward knowledge* — because that
> stance survives war and the AI-driven devaluation of professions, while a profession does not.
> Per target-audience.md's own stated precedence ("where this document and others conflict, this
> one governs"), that is the current framing; this page's "movement teachers" line is historical
> and narrower than the product now is. Read target-audience.md for the live definition.

---

## One-line positioning

**FlowOS is the professional platform for people who teach movement.**

---

## The problem we solve

Movement teachers — yoga instructors, pilates coaches, dance teachers, martial arts trainers — create real value for their clients. But the current model is broken:

- The studio owns the booking platform → teacher's clients are locked in
- The studio owns the brand surface → teacher's identity is invisible
- When a teacher leaves → their history, reviews, and audience reset to zero
- Teachers are treated as staff, not as independent professionals with portable careers

This is **hoteling** — studios provide space, teachers provide value, but the platform captures the relationship. FlowOS inverts this.

---

## The FlowOS model

### Three layers of identity

```
Teacher (portable brand)
    ↕  collaboration
Studio (venue + infrastructure)
    ↕  powered by
FlowOS (the invisible layer)
```

**Teacher** — owns their profile, clients, booking history, reviews, and brand assets. Works across one or multiple studios. Their audience follows them, not the venue.

**Studio** — provides physical space, scheduling infrastructure, and community. Earns through occupancy and quality of space, not through data lock-in. Attracts better teachers by being a better venue.

**FlowOS** — the layer that makes portability possible. Invisible to end clients (who see the teacher's or studio's brand), essential to both parties.

### The network loop

```
More teachers with strong portable brands
    → better teachers choose quality studios
    → studios compete on space quality, not lock-in
    → clients follow great teachers across venues
    → teachers earn more, grow faster
    → more teachers join FlowOS
```

This is a two-sided marketplace with a genuine network effect. Unlike generic booking tools, FlowOS becomes more valuable as more teachers and studios join.

---

## Target audiences

### Primary: Independent movement teachers

**Who:** Yoga instructors, pilates coaches, dance teachers, martial arts trainers, movement coaches, meditation teachers. Solo practitioners or small operations.

**Pain:** No professional brand, dependent on studio platforms, clients "belong" to the studio, admin takes hours per week.

**Job to be done:** "I want to run my practice professionally — bookings, payments, client communication — without building it from scratch or hiring a developer."

**FlowOS promise:** Complete professional presence in minutes. Your brand, your clients, your revenue. Wherever you teach.

### Secondary: Movement studios

**Who:** Yoga studios, pilates centres, wellness spaces, fitness studios. 2–30 instructors, physical location(s).

**Pain:** Finding and retaining quality instructors, managing complex multi-instructor scheduling, generic booking tools that look like booking tools.

**Job to be done:** "I want my studio to be the place great teachers choose to work, and I want operations to run smoothly without a full-time admin."

**FlowOS promise:** The platform that attracts quality teachers because it respects their independence. Full studio operations without the overhead.

---

## Open source strategy

FlowOS's kernel is Apache 2.0 licensed and built in public. This is a strategic choice, not just an ethos:

- **Teacher trust:** A teacher putting their business on FlowOS needs to know there is no platform risk, no pricing surprise, no acquisition that changes the terms. Open source is the proof.
- **Community:** The best features will come from teachers and studio operators who use the product daily. Open source makes that contribution possible.
- **Distribution:** Teachers recommend tools to other teachers. An open, transparent project earns that recommendation faster than a VC-backed SaaS.
- **Future revenue:** Managed cloud hosting, white-label, and enterprise studio plans fund development without compromising the open core.

### Revenue model (planned)

| Tier | Who | Model |
|------|-----|-------|
| Self-hosted free | Technical teachers and studios | Apache 2.0, free forever |
| Managed cloud | Teachers who want zero infra | Monthly flat fee, no revenue cut |
| Studio plan | Multi-instructor studios | Per-seat or flat monthly |
| White-label | Studio groups, franchises | Custom pricing |

Zero percentage cuts from teacher revenue. Ever. This is a core commitment.

---

## What FlowOS is not

- Not a marketplace where FlowOS takes a cut of bookings
- Not a social network or content platform
- Not a generic booking widget that could be for restaurants or barbers
- Not trying to be the Mindbody of yoga (enterprise, expensive, bloated)
- Not dependent on venture capital or growth-at-all-costs

---

## North star metric

**Teacher retention at 12 months.**

A teacher who has used FlowOS for 12 months has built their client base, their brand, and their booking workflow on the platform. They are deeply retained and become the best distribution channel for new teachers. Everything in the product should be optimised for reaching this moment.

---

## Phase 1 success (M1 MVP)

A single yoga teacher can:
1. Create their FlowOS profile in under 10 minutes
2. Have a live public booking page with their branding
3. Accept bookings and payments online
4. Manage their schedule and send automatic reminders
5. See their client list and visit history — owned by them

This is the foundation. Everything else builds from here.

---

## References

- `docs/product/mission.md` — philosophical foundation that grounds this vision (TRC-MISSION-001)
- `docs/product/personas-and-workflow-journeys.md` — detailed persona definitions
- `docs/product/mvp-scope.md` — M1 feature scope
- `docs/product/ux-ia.md` — information architecture baseline
- the `platform-landing` reference mockup — visual expression of this vision (retired)
