# Customer Journey Map — Three Facets

Trace ID: TRC-CJM-001
Status: Draft. Synthesises journey STAGES (over time) and the analytics events needed at
each, on top of the already-settled facet/persona, onboarding, and discovery specs. This
document is the time-axis layer; it does NOT redefine who the facets are or what they do.

Source specs (do not duplicate — this references them):
- personas-human-first.md (TRC-PERSONAS-HF-001) — who each facet is, motivations, key actions.
- onboarding-spec.md (TRC-ONBOARDING-001) — single entry, wizard, verification gate.
- search-discovery.md (TRC-PRODUCT-SEARCH-001) — first-contact / discoverability.
- role-as-activated-facet-ux-entry.md (TRC-ROLE-FACET-UX-001) — facet activation as a journey node.
- human-first-model-spec.md §HF-7, discipline-taxonomy.md — element/discipline feed.

What is NEW here and not elsewhere: (1) the journey as ordered STAGES over time, (2) the
cross-facet activation transition as a first-class journey node, (3) the analytics events to
instrument per stage (a current white-spot — no event model exists yet).

---

## The five stages (shared spine)

All three facets move through the same five-stage spine; the content of each stage differs by
facet. The spine:

1. **Contact** — first awareness, before any account. Through a person/space, not an abstract app.
2. **Registration** — single entry, lightweight (phone+OTP), no role-split before signup.
3. **Activation** — the wizard + first meaningful action that makes the facet "real" for the user.
4. **Regular use** — the repeating loop that defines retention.
5. **Facet transition** — (cross-cutting, not always reached) activating an additional facet.

Stage 5 is the structural novelty of FlowOS and is treated as its own node (see last section):
because facets are activated over one identity, a person can move from Student to also-Teacher
without a new account — a transition ordinary platforms do not have.

---

## What gates what (the verification boundary)

A single hard gate sits between stages, settled in onboarding-spec:

- **Browsing is open** — Contact and early exploration need no verified contact.
- **Booking / Commitment / appearing as a confirmed participant require a verified contact.**

So the funnel deliberately keeps friction near-zero at Contact→Registration and raises it only
where commitment begins. Instrument the verification step as a distinct conversion point.

> **This gate is now ENFORCED — measured 2026-08-31 (#4852), after being intent-only for months.**
> Both halves that were missing have shipped, and this note records which, because the paragraph above
> was written in the present tense while nothing enforced it and #3640 was filed as an S1 funnel blocker
> on the strength of reading it that way:
>
> - **The sender** (#3665). `HandleRegister` now calls `GenerateEmailConfirmationTokenAsync` and sends
>   the link (`AccountEndpoints.cs`). A failed or unconfigured send does **not** fail registration — the
>   account is real and is signed in regardless.
> - **The gate** (#4787, owner authorization 2026-08-30). Booking and waitlist enrolment refuse an
>   account whose email is unconfirmed, enforced **in the domain** — `Booking.Create` and
>   `WaitlistEntry.Join` throw `booking.email_not_confirmed` — not at the UI. The self-service callers
>   (`PublicBookingEndpoints`, `EventDetailClient`) resolve it through `ActorEmailConfirmationLookup`,
>   which reads `FlowOSUser.EmailConfirmed` from the store rather than from the auth cookie — the cookie
>   is not reissued when the address is confirmed, so a claim would be stale exactly when it mattered.
>
> **Two things this note deliberately does NOT claim.** Account *creation* is still not gated on
> confirmation, by design (#3665) — a person registers, is signed in, and browses; only the commitment
> act is refused. And the OAuth paths set `EmailConfirmed = true` deliberately and correctly, because
> the provider owns the mailbox and has already checked it — that is not a hole in the gate, it is the
> gate being satisfied by a stronger proof.
>
> There is still no `RequireConfirmedAccount` anywhere, and there should not be: an ASP.NET Identity
> page-level flag would gate *browsing*, which this section says is open. Do not read its absence as
> the gate being absent — that inference is what produced #3640.

---

## Student journey

| Stage | What happens | Settled? |
|---|---|---|
| Contact | Finds a **specific teacher or space** via search / local / AI discovery, or a shared practitioner page — not "a yoga app". | ✅ discovery spec |
| Registration | Single landing, phone+OTP. "Not sure yet" routes to Student (lowest-friction default). | ✅ onboarding |
| Activation | Wizard: picks у-сін elements (drives the feed) → lands on discovery feed filtered to those elements → **first booking** (requires verification). | ✅ onboarding / feed |
| Regular use | Returns to *their* teachers; sees where they teach; books at times that suit them; builds own Довіра through attendance consistency. | ✅ persona |
| Transition | Reaches the point of wanting to teach → activates **Teacher facet while remaining a Student**. | ✅ facet-entry |

**Defining loop (retention):** book → attend → (own Довіра grows) → return to the same teacher.
The north-star is teacher retention, but the Student loop is what feeds a teacher's continuity.

---

## Teacher (Practitioner facet) journey

| Stage | What happens | Settled? |
|---|---|---|
| Contact | Arrives seeking **independence**: a public page and client base that stay with them, not the venue. | ✅ market-thesis / persona |
| Registration | Same single entry; activates Teacher facet (self-serve, no mastery gate — trust ≠ mastery). | ✅ onboarding / facet-entry |
| Activation | Completes profile (disciplines, у-сін, availability); claims/declares first slot; first session run and marked. | ✅ persona |
| Regular use | Declares Intent (Намір) → Commitment → runs sessions → marks occurrence → Довіра grows from completed acts; retains students (the connection is platform-held, not venue-held). | ✅ persona / trust |
| Transition | Starts renting/owning a space → activates **Host (Studio) facet**, same identity. | ✅ facet-entry |

**Defining loop (north-star carrier):** declare → commit → run → mark → trust grows → students
return. **Teacher retention at 12 months is the north-star metric** — this loop is what it measures.

---

## Host (Studio facet) journey

| Stage | What happens | Settled? |
|---|---|---|
| Contact | Arrives to **manage a space** and attract talent — including filling non-peak time. | ✅ persona / market-thesis |
| Registration | Same single entry; activates Studio (Host) facet. | ✅ onboarding |
| Activation | Describes the space (rules, capacity, disciplines welcomed — place schema); publishes first slots. | ✅ persona / place schema |
| Regular use | Publishes slots → Practitioners claim → confirms Commitment → witnesses occurrence; fills empty time with young teachers; builds Studio Довіра through reliable provision. | ✅ persona |
| Transition | (If also teaching) holds Teacher facet in parallel — host==teacher is one person, handled. | ✅ facet model |

**Defining loop:** publish slots → teacher claims → session occurs → reliable-provision Довіра
grows → teachers return. The "fill empty time" path (non-peak slots to young teachers) is an
operational loop that runs here — it benefits all three facets (see brief).

---

## Block-schema view (the journey as a flow)

```mermaid
flowchart LR
    C["Contact<br/>(via person/space)"] --> R["Registration<br/>(single entry, phone+OTP)"]
    R --> W["Wizard<br/>(у-сін + preferred facet)"]
    W --> V{"Verification<br/>(gate)"}
    V -->|"browse only"| EXP["Exploration<br/>(no commit)"]
    V -->|"verified"| ACT["Activation<br/>(first booking / slot / session)"]
    ACT --> REG["Regular use<br/>(facet-specific loop)"]
    REG --> T{"Facet<br/>transition?"}
    T -->|"yes"| NEW["Activate additional facet<br/>(same identity)"]
    T -->|"no"| REG
    NEW --> REG
    classDef gate fill:#3a2a1a,stroke:#a85,color:#fff;
    classDef node fill:#1a3a3a,stroke:#5a8,color:#fff;
    class V,T gate;
    class C,R,W,ACT,REG,NEW node;
```

---

## The facet-transition node (FlowOS's structural novelty)

Ordinary CJMs treat user types as separate funnels. Here they are not: because **roles are
activated facets over one identity**, the most important journey moment is often the
**transition between facets**, which has no equivalent in venue-centric tools:

- Student → also-Teacher (a student reaches the point of teaching).
- Teacher → also-Host (a teacher starts renting/owning a space).

Each transition is self-serve (no threshold, no mastery gate — beware reintroducing tiers;
trust ≠ mastery). Instrument each transition as a high-value conversion event — it is a core
signal that the human-first model is working (people growing across stages of their practice
life, the literal premise of the product).

---

## Analytics — events to instrument (CURRENT WHITE-SPOT)

Honest status: a journey event model does **not yet exist**. The north-star (teacher retention
at 12 months) is defined; the per-stage event set is not. This section proposes the minimum
events to make the funnel measurable. To be confirmed, not yet settled.

| Stage | Proposed event(s) | Why it matters |
|---|---|---|
| Contact | `discovery_page_view` (practitioner/studio page, source) | top-of-funnel by source (SEO/GEO/local/referral) |
| Registration | `registration_started`, `registration_completed`, `contact_verified` | signup conversion + the verification gate |
| Activation | `wizard_completed`, `elements_selected`, `facet_chosen`, first `booking_made` / `slot_published` / `session_run` per facet | activation conversion per facet |
| Regular use | `session_attended` (Student), `session_run`+`occurrence_marked` (Teacher), `slot_filled` (Host), `trust_delta` | the retention loops; feeds north-star |
| Transition | `facet_activated` (from→to) | the structural-novelty signal |

Design constraints on analytics (from the trust model — do not violate):
- Analytics events are **operational facts**, not trust signals. A `trust_delta` event records
  that trust moved (a fact); it never lets the analytics layer *assign* trust. (Invariant 3.)
- No event may expose another participant's raw acts (privacy, invariant 7) — aggregate only.
- Events serve product measurement, not user ranking — they must not become a back-door
  reputation score (the social-rating boundary).

---

## Open (to confirm, not blockers for the map above)
1. Exact event schema + property set per event (owner of the analytics spec).
2. Attribution model for Contact stage (which discovery source gets credit).
3. Retention definition windows (what counts as "retained" at 1/3/12 months per facet).
4. Whether the transition node needs sub-events (prompted vs self-initiated activation).
