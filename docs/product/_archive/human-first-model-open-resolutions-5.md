# Human-First Model — Open Question Resolutions (cont. 5, final)

Trace ID: TRC-HUMAN-FIRST-REQ-001-R5
Extends: resolutions logs 1–4 (append-only). Closes the remaining OPEN items.

---

## RESOLVED — OPEN-2: Practitioner expectations ↔ Host place fields

- A practitioner declares **expectations** of a place (not "requirements" in a hard
  sense) — e.g. room acoustics / ability to make noise, **capacity**, **accessibility
  (ramp / step-free access for people with disabilities)**, and similar properties.
- These **match against the fields the Host fills in describing their place.**
- So there is **one shared vocabulary of place characteristics**: the Host
  *declares* the place's properties; the Practitioner *expects/filters* on the same
  properties; the system matches expectation ↔ declaration.
- Implication: a single **Place-characteristics schema** drives both the Host's
  place-description form and the Practitioner's expectation filter. Example fields:
  capacity, noise-permitted, accessibility (step-free/ramp), and more (full field
  list = authoring work, but the schema is shared & symmetric).

## RESOLVED — OPEN-3: Blog vs Content Hub

- **One mechanism.** The per-person blog (practitioner / host) and the Content Hub
  are the **same system** — not two. Practitioner and Host content/blog is the
  Content Hub applied at the person/facet level. Do not build a second blog system.

## RESOLVED — OPEN-4: Host-less event variant = variant В

- "Without a host" means simply: **no Host actor participates in the act.** The
  model does **not care why** there is no host (external venue not on the platform /
  online / open space like a park — all the same to the model).
- Consequences:
  - No Host side → **no host trust-signal** for that event (no host party to move
    the scales, none to receive it).
  - No Host place → **no place-matching** step (OPEN-2 matching simply doesn't apply).
  - Everything else (Намір → Коммітмент → occurrence → optional weighted act among
    the present participants) works identically.
- This needs no new trust model — it's the same act schema with the Host participant
  absent. Just another act-type configuration to author in the taxonomy (Epic #452).

## OPEN-6 — NOT resolved separately (by design)

- The vision.md term-shift (teacher/studio/client → Seeker/Practitioner/Host as
  facets of one person) is **not handled as a standalone decision.** It will be
  expressed by the proper specification we now assemble from all of the above, and
  any constitutional/vision amendment flows through governance at that point — not
  as a side edit here.

---

## Status: open questions for the human-first model are CLOSED at model level
Resolved: OPEN-1, OPEN-2, OPEN-3, OPEN-4, OPEN-5 (incl. weight model already in
trust-economy), OPEN-7. OPEN-6 folded into the upcoming specification.

Remaining work is **authoring, not deciding**:
- Slot the Намір/Коммітмент/event act-types into the act taxonomy + delta/multiplier
  table (Epic #452 domain blueprint).
- Define the full Place-characteristics field list (shared host-declares /
  practitioner-expects schema).
- Assemble the proper human-first specification from requirements + these 5
  resolution logs; route any vision/constitution amendment through governance.

## Next step (owner-directed)
"From everything we've generated, make a proper specification." → consolidate
human-first-model-requirements.md + resolution logs 1–5 into a single clean
specification, then derive the Claude Code prompt (realignment epic, personas
addendum via governance, archetypes, registration/onboarding, facet model,
Намір/Commitment/event domain, place-characteristics schema, unified Content Hub).
