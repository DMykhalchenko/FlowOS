# Mobile Workspace Navigation

Trace IDs: TRC-UI-MOBILE-NAV-001
Related: #648, #349

## Purpose

Define the mobile navigation pattern for the authenticated workspace shell (`MainLayout`). The prior mobile treatment — a horizontal-scrolling tab strip — clips destinations and hides the active context for the 12 workspace areas. This spec adopts the **icon rail + drawer** pattern (variant A from the #648 mockups).

This document specifies behaviour, breakpoints, states, and accessibility. It does not implement components; a follow-up task delivers it.

> **Amended 2026-06-10 (#847):** the persistent **icon rail** is dropped in favour of a plain
> **off-canvas drawer**. In review the always-on 56px rail ate content width on small screens and
> read poorly. The drawer model below supersedes the rail; the accessibility contract is unchanged.

## Chosen Pattern — Off-canvas Drawer

| | Decision |
|---|---|
| **Content** | Full-width on mobile (`grid-template-columns: minmax(0, 1fr)`); no persistent rail eating width. |
| **Trigger** | A **hamburger (☰) in the header** opens the drawer. |
| **Drawer** | Slides in from the left over a scrim (~264px, max 82vw) listing **all** destinations (icon + label) with the FlowOS brand / studio header. |
| **Close** | Tap a destination, tap the scrim, the in-drawer toggle (✕), or press `Esc`. |
| **Why** | Gives mobile content the full width, keeps all destinations one tap away, and matches the calm washi shell instead of a cramped rail. |

Rejected alternatives (see #648): **persistent icon rail** (ate width, cramped — the superseded
variant), **bottom navigation** (4 items + "More" hides half the destinations).

## Breakpoints

| Width | Layout |
|---|---|
| ≥ 760px (desktop/tablet) | Current full sidebar: 248px labelled vertical nav (`grid-template-columns: 248px minmax(0,1fr)`). Unchanged. |
| < 760px (mobile) | Two-layer: fixed icon **rail** + overlay **drawer**. The main content fills the remaining width (`minmax(0, 1fr)` — see #642). No page-level horizontal scroll. |

## Rail (mobile, always visible)

- Width ~62px; vertical stack; icons 24px from the FlowIcon pack (see `docs/ui/ui-system-spec.md` §2 and the FlowIcon-only rule in `design-system.md`).
- Order: menu toggle (☰) → Dashboard → the next most-used staff destinations that fit one screen height.
- Active destination: filled `--take` tile (matches desktop `.active` treatment).
- The rail itself never scrolls horizontally and never widens the page (`min-width: 0; max-width: 100%`).

## Drawer (mobile, on demand)

- Slides in from the rail edge over a scrim; width ~212px; lists all 12 destinations with icon + label, plus the studio name header.
- Open triggers: tap ☰; optionally tap a rail icon to open the drawer scrolled to that item.
- Close triggers: tap a destination, tap the scrim, press `Esc`, or swipe left.
- Active item highlighted with `--take-lo` background + `--take` text (matches `.flow-nav-link.active`).

## States

| State | Spec |
|---|---|
| Rail collapsed (default) | Icons only; tooltip/label only inside the drawer. |
| Drawer open | Scrim dims content; body scroll locked; focus moves into the drawer. |
| Active section | Indicated in both rail (filled tile) and drawer (tinted row). |
| Studio-less user | Rail shows only Dashboard + ☰; drawer lists only what the user is authorized for (navigation visibility never exceeds authorization — see #637). |

## Accessibility

- The drawer is a focus trap while open; `Esc` closes it and returns focus to the ☰ toggle.
- ☰ toggle carries `aria-expanded` and `aria-controls` referencing the drawer; the drawer has an accessible name (the studio name).
- All rail icons have accessible names (`aria-label`), since the label is visual-only on the rail.
- The slide/scrim animation respects `prefers-reduced-motion` (instant open/close) — see the motion contract in `docs/ui/frontend-architecture-and-client-experience.md`.
- Rail and drawer targets meet the minimum tap-target size (44px) from `docs/ui/accessibility-responsive.md`.

## Follow-Up Implementation Task

Build task (linked from #648): implement the rail + drawer in `MainLayout` behind the `< 760px` breakpoint, gated by the StudioStaff policy like the desktop nav, with the focus-trap/`Esc`/reduced-motion behaviour above, replacing the horizontal-scroll nav.

## References

- `docs/ui/README.md`
- `docs/ui/ui-system-spec.md` (§2 Icon system)
- `docs/ui/design-system.md` (Iconography — FlowIcon-only)
- `docs/ui/accessibility-responsive.md`
- `docs/ui/frontend-architecture-and-client-experience.md` (motion, focus)
