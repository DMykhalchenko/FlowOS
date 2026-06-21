# Session onboarding — UI shell/feed package: what it is, what's canonical, ЦУ (read first)

Trace ID: TRC-AI-ONBOARD-UISHELL-001

## Why this document exists

A fresh Claude Code session walking the verification scenarios (TRC-AI-PROMPT-VERIFY-001)
has no memory of how the UI shell/feed package was designed. This is the narrative thread +
standing instructions (ЦУ) so you don't take a stale mockup for the эталон, re-derive
settled decisions, or "make ерунду." Read this BEFORE the verification prompt. Truth lives
in the docs (Trace IDs below), not in any single mockup file.

---

## What FlowOS is (one paragraph)

Open-source platform for in-person practical-skill transfer (yoga, martial arts, dance,
music, crafts, tutoring) — anything needing physical presence. Ukrainian market, post-war
framing. Stack: .NET 10 / Blazor Server / PostgreSQL / EF Core / CQRS / DDD / vertical-slice
/ modular monolith. A trust-economy is the load-bearing core. One person = several **facets**
(Practitioner / Studio-Host / Student), not separate accounts. Repo conventions and hard
rules are in the project brief; this doc is about the UI package + verification.

## The story of this package (why the mockups look the way they do)

The UI went through a long iteration (feed-card v1→v19). Key turns, so you read the mockups
correctly:
- The avatar stopped being a filled gradient "cube" and became an **ouroboros ring** of
  discipline-light (TRC-AVATAR-OUROBOROS-001). The ring geometry (gap-per-glyph, centring) is
  NOT finished, so in the feed-item the accent slot currently uses a **plain circle** of the
  same shape — interim, on purpose. Do not treat "it's a plain circle, not a ring" as a bug.
- The shell became OS-like: top-bar + content + floating nav-dock. The dock was **reduced
  from 4 buttons to 3** (Стрічка · Календар · Профіль); Пошук was removed until it earns its
  place. `_mockup-17-shell-final.html` still SHOWS 4 buttons — the spec text (TRC-SHELL-001)
  wins over the picture.
- Trust got a "light" model (no scores, no +/−, no numbers); mastery is +1 per participation,
  unconditional; trust mutates only with three contributions (TRC-TRUST-3CONTRIB-001).
- The mockup files were lost in a save-sync failure and manually restored, then de-duplicated.
  That's why there was a moment with missing/old mockups — it's resolved; the canonical set is
  `_mockup-13 … _mockup-19` + `_mockups-index.md`.

## Canonical docs (the эталон — read these, not your assumptions)

Product docs in `docs/product/`:
- `shell-os-navigation-feed-path.md` — **TRC-SHELL-001** (the shell; canonical for nav/layout)
- `feed-component-vocabulary.md` — **TRC-FEED-VOCAB-001** (feed/feed-item/stack + composition law)
- `feed-projection-and-forward-navigation.md` — TRC-FEED-PROJECTION-001
- `avatar-ouroboros-ring.md` — TRC-AVATAR-OUROBOROS-001
- `calendar-grid-of-feed-stacks.md` — TRC-CALENDAR-001
- `icon-adapter-solar-registry.md` — TRC-ICON-ADAPTER-001
- `information-architecture-and-navigation.md` — TRC-IA-NAV-001
- `trust-mutability-three-contributions.md` — TRC-TRUST-3CONTRIB-001
- `ui-lightness-tonal-zones.md` — TRC-UI-LIGHTNESS-001 (lightness via tonal zone-joins, not paleness; contrast floor)
- `customer-journey-map.md` — TRC-CJM-001 (the 5-stage spine, 3 roles)
- `verification-scenarios-and-quality-matrix.md` — TRC-VERIFY-SCENARIOS-001 (scenarios + matrix)

UI in `docs/ui/`: `_mockups-index.md` (full index — read it first; it labels which mockups are
FINAL vs SUPERSEDED), `_mockup-13 … _mockup-19.html`, `icon-registry.solar.reference.json`.

Prompts in `docs/ai/prompts/`: `ui-shell-feed-analysis-planning.md` (TRC-AI-PROMPT-UISHELL-001,
design/plan — already executed), `demo-environment-bogus-seed.md` (TRC-AI-PROMPT-DEMOSEED-001,
the Bogus scenarios you seed from), `verification-walkthrough-quality-matrix.md`
(TRC-AI-PROMPT-VERIFY-001, the walk you run after this onboarding).

## Which mockups are canonical vs stale (so you don't validate against the wrong picture)

CANONICAL (the shell/feed package): `_mockup-13` (feed-item card), `_mockup-14` (ouroboros),
`_mockup-15` (calendar), `_mockup-16` (fade edge), `_mockup-17` (shell — but dock=3 per spec,
not the 4 it draws), `_mockup-18` (feed-path + focus-detail), `_mockup-19` (composition law).
SUPERSEDED-LOOK (older flow mockups `_mockup-00 … _mockup-12`): useful for screen INTENT
(settings, schedule, booking, attendance, profile, landing) but their VISUAL is older than the
shell package — `_mockups-index.md` marks each. When a superseded mockup and a canonical doc
disagree on look, the doc + the 13–19 package win.

## Standing instructions (ЦУ) for the verification session

1. **Эталон = the docs (TRC-*), not any single mockup.** A mockup is an illustration; where a
   picture and the spec text differ, the spec wins (the dock-4-vs-3 case is the canonical
   example). You MAY propose improvements as you go, but PASS = doc-conformance.
2. **You have Bogus demo profiles** — seed the role scenarios (TRC-AI-PROMPT-DEMOSEED-001) and
   walk them by the formula **Actor → Намір → Realization → Consequences**
   (TRC-VERIFY-SCENARIOS-001), from the LANDING through to the last screen of each scenario.
3. **Grade the component × device matrix** (TRC-VERIFY-SCENARIOS-001): finite components ×
   {mobile, tablet, desktop, weak Android, PWA offline}. A cell passes when it matches the
   owning doc. Finite sets → grading terminates; don't polish past the matrix.
4. **Landing is in scope and NOT yet updated** to the new visual language — expect divergences
   there; flag them, don't assume the landing is already correct.
5. **Two accent shapes stay distinct on every device:** person = circle/ouroboros, feed-type =
   squircle. Person accent being a plain circle (not the ring) is interim, not a defect.
6. **Layout law:** narrow = bottom-sheet, wide = master-detail; decided by CSS breakpoint /
   container query, never a C# `if(IsMobile)`. Master ~400px fixed, detail elastic.
7. **Icons via the Solar adapter** (FlowIcon + IIconRegistry, embedded JSON, inline SVG) — must
   render offline (no CDN). Type icons sit in a squircle.
8. **Hard rules still apply while fixing divergences:** no cross-module refs, ITenantOwned,
   no changes beyond the divergence (rule №6), new domain behaviour → unit test before PR,
   `./dev.ps1 fast` before commit (never `--no-verify`), issues/PRs via `flowos issue start` / `flowos issue finish` / `flowos pr open`.
9. **Stance the owner expects:** lead with where things BREAK, then what's good; don't be
   agreeable by default; verify against files, don't trust assumptions; communication in Russian.

## How to start
1. Read `docs/ui/_mockups-index.md`, then the TRC-SHELL-001 + TRC-FEED-VOCAB-001 docs.
2. Confirm the canonical mockups (13–19) are present in the repo (they arrived via the cleanup
   PR). If something is missing, STOP and flag — do not validate against a stale mockup.
3. Seed the Bogus scenarios (TRC-AI-PROMPT-DEMOSEED-001), then run the verification walk
   (TRC-AI-PROMPT-VERIFY-001) with the standing instructions above.
