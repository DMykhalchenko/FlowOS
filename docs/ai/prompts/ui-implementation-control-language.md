# UI implementation — control language, dock, auth (Claude Code)

Trace ID: TRC-AI-PROMPT-UIIMPL-001

## Purpose
Implement the FlowOS OS-like UI per the agreed control language. The look/behaviour is settled and
documented; build FROM the docs, do not re-derive. Staged, with stop-points.

## Read first (these are LAW — build from them, do not reinterpret)
```
docs/product/ui-control-language.md      TRC-UI-CONTROLS-001  ← lines-over-forms, dock, buttons, fields, plate
docs/product/ui-lightness-tonal-zones.md TRC-UI-LIGHTNESS-001 ← tone not line, contrast floor, depth via transparency
docs/product/shell-os-navigation-feed-path.md TRC-SHELL-001   ← shell: top zone + content + bottom dock
docs/product/feed-component-vocabulary.md TRC-FEED-VOCAB-001  ← feed-item composition
docs/product/avatar-ouroboros-ring.md    TRC-AVATAR-OUROBOROS-001 ← avatar + aura (tonal plateaus)
```

## Canonical mockups (the visual truth) — in `docs/ui/`
After the cleanup step below, these are the ONLY canonical mockups for this work:
- `navdock6.html` — the nav-dock (3 keys, recessed-key tone feedback, vertical hairline separators,
  no border/shadow, fade above, compact height). Identical on all devices; only width adapts.
- `auth-3btn.html` — auth screen: logo (mono wordmark) · live-line fields · 3-button dock-plate
  (mode-toggle · Соцмережі · Підтвердити). NO fill on the plate — accent key marked by tone/colour.
  Confirm label = «Увійти»/«Зареєструватися» by mode; mode-toggle shows where-to-go. Providers open as
  a bottom-sheet on mobile (Google/Meta/GitHub appear only when a provider token exists; phone-OTP only
  when OTP is implemented). Registration minimal (email+password) → profile in onboarding.
- `input-line.html` — the live-line field (underline grows scaleX 0→1 on focus + floating label).
- `avatar-aura-final.html` — avatar disc (no border) + aura as concentric tonal plateaus.
- `feed-barrel-z2.html` — feed as a large-radius barrel (live lines: shorten/fade + Z tilt on scroll;
  snap toggle; haptic/click on key change). prefers-reduced-motion → flat list.
- `seamless-zones.html` — tonal zone-joins reference (no lines between zones).

## STOP POINTS
1. Cleanup mockups (below) → report → STOP.
2. Implement the control primitives (dock, line-field, segmented/toggle, plate, button) as Blazor
   components per TRC-UI-CONTROLS-001 → STOP for review.
3. Implement the auth screen from `auth-3btn.html` → STOP.
4. Wire the dock into the shell; apply lightness/zones → STOP.

## PHASE 1 — cleanup the mockup folder
In `docs/ui/`, the canonical files above are the keepers. DELETE the superseded iteration versions
(they were design steps, now noise):
```
navdock.html navdock2.html navdock3.html navdock4.html navdock5.html navdock-line.html
auth-login.html auth-login2.html auth-login3.html auth-form-line.html auth-form2.html auth-dock.html
feed-barrel.html feed-barrel-radius.html feed-barrel-snap.html feed-barrel-z.html
avatar-aura-mid.html avatar-aura-rings.html avatar-aura-tonal.html
_logo_check.svg _wordmark_b64.txt _logo_variants.json _logo_inner.txt _logo_mono.svg _persist-test.md
```
Keep: `navdock6.html`, `auth-3btn.html`, `input-line.html`, `avatar-aura-final.html`,
`feed-barrel-z2.html`, `seamless-zones.html`, plus the existing `_mockup-13…19`, `_mockups-index.md`,
`logo-colors.html` (logo decision reference). Report the keep/delete lists, then STOP.
(If these canonical files are not yet in `docs/ui/`, they are in the chat outputs — copy them in first.)

## PHASE 2 — control primitives (Blazor)
Per TRC-UI-CONTROLS-001 §1–3 and "CODE / IMPLEMENTATION FLAGS":
- `FlowDock` — bottom floating dock, 3 keys, recessed-key feedback (tone-shift `--key-press` + content
  sink 1–1.5px, NO shadow), vertical hairline separators on a non-moving layer, no border/shadow, fade
  above. Identical button form all devices; only width adapts. Reference: `navdock6.html`.
- `FlowLineField` — bottom-line field, floating label (`:not(:placeholder-shown)`), underline grows
  scaleX 0→1 with minimal take glow. The line is a component-owned value (state/CSS var), not a static
  border. Reference: `input-line.html`.
- `FlowSegmented` / toggle — state via a moving line (spring), optional centred vertical hairline via
  `grid 1fr auto 1fr`; no solid baseline unless adjacency needs it.
- `FlowPlate` — a grouping container (the dock-plate pattern) for logically-together controls; hairline
  separators only between neighbours inside it.
- Button rules: fill ONLY for a standalone primary; on a plate the accent key is tone/colour, no fill.
Provide light + dark token ladders incl. `--key-press`, `--line`, `--line-soft`, take-glow. STOP for review.

## PHASE 3 — auth screen
Build `/account/sign-in` (+ register as the same screen) from `auth-3btn.html` using the Phase-2
primitives. Mono wordmark via inline SVG + `currentColor`. 3-button dock-plate. Providers behind
«Соцмережі» as a bottom-sheet on mobile / inline plate on wider screens, each provider rendered only
when its token exists; phone-OTP button only when OTP exists. Minimal registration. STOP.

## PHASE 4 — shell wiring + lightness
Wire `FlowDock` into the shell (TRC-SHELL-001); apply tonal zones / fade / contrast floor
(TRC-UI-LIGHTNESS-001) across the shell surfaces. STOP.

## Hard rules (unchanged)
No cross-module refs; ITenantOwned; no logic in infra/app that belongs in domain; new domain behaviour →
unit test before PR; `./dev.ps1 fast` before commit, never `--no-verify`; issues/PRs via `flowos-github`
(never raw `gh`); no abstractions beyond the task (rule №6). Stance: lead with where it breaks; verify
against files; Russian in chat.
