# Verification scenarios & quality matrix — Actor → Intent → Realization → Consequences

Trace ID: TRC-VERIFY-SCENARIOS-001
Status: DRAFT (owner 2026-06-19). The model for verifying the implemented UI against the fixed docs:
role-based scenarios (a formula) + a component × device quality matrix. Feeds two Claude Code prompts:
the Bogus demo-environment prompt and the verification prompt. Sits BESIDE the customer-journey map
(TRC-CJM-001) — CJM is the time-axis (stages "when"); this is the unit-of-test structure ("what we
check"). Grounded in ADR-0007 (test-data strategy: seed through the domain, Bogus, demo profile).

---

## The scenario formula (owner)

Every verification scenario has four parts:

- **Actor (Актор)** — the facet: Учень / Учитель / Хост (one identity, several facets).
- **Intent (Намір)** — the intention, a domain notion (book, run a session, publish a slot). This is
  the same Намір as in the trust model — an act of intent.
- **Realization (Реалізація)** — the path through the product (screens + actions) that fulfils the
  intent. This is what we walk in the browser.
- **Consequences (Наслідки)** — what changed and must be observable afterwards (booking exists,
  presence marked, trust-light passed, aura grew). The consequences determine the Bogus start state.

The formula runs BESIDE the CJM 5-stage spine (Contact → Registration → Activation → Regular use →
Facet transition, TRC-CJM-001): a stage is the *context* (when), the formula is the *structure* of each
test (what). One scenario sits in a stage and is structured by the formula.

## Scenario set (draft — to confirm/trim with owner)

Конечне множество. Each row = one `ISeedScenario` start state + one verification walk.

| # | Actor | Intent (Намір) | Realization (path) | Consequences (Наслідки) | CJM stage |
|---|---|---|---|---|---|
| S1 | Учень (new) | Перший контакт | landing → registration → у-сін wizard → feed | profile created, feed filtered to elements | Contact→Activation |
| S2 | Учень (new) | Перше бронювання | feed → class card → book (verification gate) | booking in "Мої бронювання", event focused in feed | Activation |
| S3 | Учень (returning) | Повернення | feed-path → next step → focused detail | focus on nearest, history/light visible | Regular use |
| S4 | Учитель | Активація | profile → disciplines → first slot → session | slot published, presence path reachable | Activation |
| S5 | Учитель | Постійний цикл | Намір → Commitment → run → mark → seal | trust-light only with 3 contributions; mastery +1 | Regular use |
| S6 | Учитель | Перехід → Хост | activate Host facet (same identity) | second facet active; facet-switcher shows both | Transition |
| S7 | Хост | Активація | describe space → publish slots | slots visible, studio exists | Activation |
| S8 | Хост | Заповнення | publish slot → practitioner claims → confirm | slot filled; confirmation recorded | Regular use |

Notes:
- S5 must exercise the 3-contribution gate (TRC-TRUST-3CONTRIB-001): below three contributions, the
  event happens and mastery still accrues (+1) but trust stays frozen.
- S6 is the structural-novelty node (one identity, multiple facets) — verify the facet-switcher and
  per-facet projections (TRC-SHELL-001: each role shows its own feed projections).
- The verification gate (browse open; booking/commitment requires a verified contact) is a checkpoint
  in S2/S4/S7 — instrument it as a distinct step.

## Quality matrix — component × device (owner)

Because both sets are finite, quality is checked against a MATRIX, not free judgement. For each
(component × device) cell: the look/behaviour criteria the implementation must meet. This is the
completion criterion — a cell passes when it matches the fixed docs; do not polish beyond the docs
(rule №6). Claude Code MAY propose improvements as it goes, but the PASS bar is doc-conformance.

Components (finite — from the shell/feed package):
- FlowFeedItem (accent tuning-fork + role-stripes; TRC-FEED-VOCAB-001)
- FlowFeed (container + stacks; TRC-FEED-VOCAB-001)
- FlowCalendar (month grid + type-spines + date→mini-menu→launch; TRC-CALENDAR-001)
- Header / top-bar (facet · active-feed indicator · bell · gear; TRC-SHELL-001)
- Nav-dock (three buttons, identical form, adaptive width; TRC-SHELL-001)
- Accent (circle = person / squircle = type; TRC-FEED-VOCAB-001, TRC-AVATAR-OUROBOROS-001)
- FlowIcon (Solar via adapter; TRC-ICON-ADAPTER-001)
- Master-detail + layout law (narrow=sheet, wide=master-detail; TRC-SHELL-001)
- Fade edge under dock (TRC-SHELL-001)

Devices (finite): mobile · tablet · desktop · weak Android · PWA offline.

For each cell, the criteria come FROM the doc that owns the component (look = proportions/shape/colour
per doc; behaviour = the interaction the doc specifies; adaptivity = the layout law for that device).
Example cells:
- FlowFeedItem × mobile: accent = tuning-fork (sets row height); role-stripes Context·Essence·Details
  legible; no card stretch; detail opens as bottom layer.
- FlowFeedItem × desktop: master ~400px fixed (no stretch); detail elastic beside it.
- Nav-dock × mobile: width = card width; three buttons vertical; fade under it.
- FlowCalendar × mobile: type-spines collapse to dots; date → bottom-sheet mini-menu → launch.
- Any × weak Android: fade (not heavy blur) renders; no jank.
- Any × PWA offline: embedded icons render (no CDN); shell loads.

## How the two prompts use this
- **Prompt 1 (Bogus demo environment):** implement the scenario START STATES as `ISeedScenario`
  (through the domain per ADR-0007; Bogus for realistic values; `FLOWOS_SEED_PROFILE=demo`). Each
  scenario's Consequences define the data shape to prepare for its Actor+Intent.
- **Prompt 2 (verification):** walk each scenario by the formula (Realization on target devices in the
  browser), check Consequences, and grade every component × device cell against the matrix. Эталон =
  the fixed docs; propose improvements as you go but PASS = doc-conformance.

## Status
Draft scenario set + quality matrix. The scenario rows (S1–S8) are a WORKING DRAFT — left as-is on
purpose; corrected as needed during execution (Claude Code flags unreachable scenarios on discovery,
owner adjusts against real data). The formula, the matrix, and the two-prompt structure are settled.
