# UI mockups — dedupe, add to repo, remove stale copies (Claude Code task)

Trace ID: TRC-AI-PROMPT-UIMOCKUP-CLEANUP-001

## Purpose

The `docs/ui/` folder accumulated duplicate mockup files (browser re-downloads with
` (1)` / ` (2)` suffixes) during a manual restore. Clean them up, keep the canonical
set, and commit the shell/feed UI package to the repository. Paste into a Claude Code
session. This is a docs/housekeeping task — no app code changes.

## Context

The canonical UI mockup set is the shell/feed package `_mockup-13 … _mockup-19` plus the
earlier flow mockups `_mockup-00 … _mockup-12`, the index `_mockups-index.md`, and
`icon-registry.solar.reference.json`. A manual restore created suffixed duplicates that
must be removed. The canonical file for each is the one WITHOUT a ` (N)` suffix — these
have already been reconciled (the index without a suffix is now the full, correct version).

## STOP POINTS
1. **Discovery** — list what's there, confirm the delete set. STOP.
2. **Execute** — `git rm`/delete duplicates, `git add` the canonical set, commit.

## PHASE 1 — Discovery (report)

From `docs/ui/`, list:
1. All files matching `* (1).*` and `* (2).*` (the duplicate copies to delete).
2. The canonical counterparts (same name without the suffix) — confirm each exists.
3. Anything in git status that is new/untracked in `docs/ui/` and `docs/product/` and
   `docs/ai/prompts/` (the restored package that needs adding).

Report the three lists, then STOP for confirmation.

## PHASE 2 — Execute

### Delete duplicates
Remove every file in `docs/ui/` whose name contains ` (1)` or ` (2)` before the extension.
Expected set (confirm against discovery — do not delete anything not on this list):
```
_mockup-13-generic-feed-card (1).html
_mockup-13-generic-feed-card (2).html
_mockup-14-avatar-ouroboros (1).html
_mockup-14-avatar-ouroboros (2).html
_mockup-15-calendar (1).html
_mockup-16-dock-edge (1).html
_mockup-17-shell-final (1).html
_mockup-18-feed-path-detail (1).html
_mockup-18-feed-path-detail (2).html
_mockup-19-card-grid-accent (1).html
_mockup-19-card-grid-accent (2).html
_mockups-index (1).md
_mockups-index (2).md
icon-registry (1).solar.reference.json
icon-registry (2).solar.reference.json
```
Use `git rm` if tracked, plain delete if untracked. The canonical versions (no suffix) stay.

### Add the canonical package to the repo
`git add` the canonical shell/feed UI package if not yet tracked:
- `docs/ui/_mockup-13-generic-feed-card.html` … `_mockup-19-card-grid-accent.html`
- `docs/ui/_mockups-index.md`
- `docs/ui/icon-registry.solar.reference.json`
- `docs/product/shell-os-navigation-feed-path.md`
- `docs/product/feed-component-vocabulary.md`
- `docs/product/feed-projection-and-forward-navigation.md`
- `docs/product/avatar-ouroboros-ring.md`
- `docs/product/calendar-grid-of-feed-stacks.md`
- `docs/product/icon-adapter-solar-registry.md`
- `docs/product/information-architecture-and-navigation.md`
- `docs/product/trust-mutability-three-contributions.md`
- `docs/product/ui-lightness-tonal-zones.md`
- `docs/product/verification-scenarios-and-quality-matrix.md`
- `docs/ai/prompts/ui-shell-feed-analysis-planning.md`
- `docs/ai/prompts/demo-environment-bogus-seed.md`
- `docs/ai/prompts/verification-walkthrough-quality-matrix.md`
- `docs/ai/prompts/session-onboarding-ui-shell.md`
- `docs/ui/brand-assets-salvage-map.md`

### Verify the canonical index is the full one
Open `docs/ui/_mockups-index.md` and confirm it is the FULL index (sections: shared patterns,
shell & feed package 13–19, current mockups 00–12, trust-model iterations, archived, phase
status, backend dependencies, open verification notes). If it is the short 4 KB version
instead, stop and flag — the full version must win.

### Archive conflicting brand-assets screens (per the salvage map)
Per `docs/ui/brand-assets-salvage-map.md` (TRC-UI-BRANDASSETS-SALVAGE-001), MOVE these earlier washi-v2
studies to `docs/ui/_archive/` — they conflict with decided model (numeric trust / Щаблі / leaderboard /
rejected flow-lines / superseded landing / heavier icon direction) and must be OUT of the эталон path,
but not deleted:
```
washi-flowline-hidden-ends.html
washi-flowline-weave-tier2.html
washi-landing-decarded.html
washi-landing-wave-hero.html
washi-icon-registers.html
washi-icon-detail-density.html
```
KEEP in `brand-assets/` (salvage source / reference — do NOT archive):
`washi-mobile.html`, `washi-profile-admin.html`, `washi-admin.html` (salvage: themes, aura disc, hero,
grain, numeric font — see the map), `washi-icon-style-options.html` (kamon/crest reference for the
post-MVP icon set), `washi-logo-seal.html`, `washi-logo-gyosho-directions.html`,
`washi-wordmark-flow-draft.html` (brand reference). Use `git mv` so history is preserved.
Do NOT delete any brand-assets file; archive only. Do NOT extract/implement salvage items in this task —
that happens during shell/feed implementation; here we only relocate + commit.

### Commit
One commit, docs-only, message e.g.:
`docs(ui): dedupe restored mockups; add shell/feed UI package + verification prompts`
Do not push unless the workflow normally does; follow the repo's branch/PR convention
(`flowos issue start <N>` / `flowos issue finish` if a tracked issue is appropriate, otherwise a docs branch).

## Guardrails
- Delete ONLY the suffixed duplicates listed (after confirming in discovery). Never delete a
  no-suffix canonical file.
- This is docs-only: do not touch `src/`, do not run app builds.
- If any ` (2)` file turns out to differ meaningfully from its canonical (size mismatch),
  flag it before deleting rather than assuming it's a pure duplicate.
