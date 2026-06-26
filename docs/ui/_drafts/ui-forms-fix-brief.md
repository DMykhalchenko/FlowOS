# UI/UX Fix Brief — Forms, Inputs, Buttons, Sidebar, Tables

Trace ID: TRC-UI-FORMS-FIX-001
Supplements: `claude-code-handoff-addendum.md` (extends fixes #1–#10 there)
Source: build review screenshots 2026-06-09 (admin dark theme)
Status: Actionable — tracked by Epic #838.

---

## Goal

Fix systemic UI/UX problems in the FlowOS Blazor admin. The current build renders bare, full-width
inputs with no form system — it reads like Bootstrap 2/3, not the washi design system. Fix this at
the **component layer** (Flow* primitives + shared form layout), then sweep all admin pages to use
it. Do NOT fix pages one-by-one with local styles.

Read first: `ui-system-spec.md` (components, tokens), `../product/design-concept.md` (washi tokens),
`design-system.md` (message standards, a11y), `claude-code-handoff-addendum.md` (fix list #1–#10 —
this brief extends it), `booking-flow-waitlist-availability.md` (booking selection instead of GUIDs).

## 1. Form layout system (the root cause)
- `FlowForm` / `FlowField` layout: forms **max-width 600–640px** (never full content width),
  left-aligned within the panel.
- Vertical rhythm: label → input → help/error with consistent spacing (≈6px label→input, 20–24px
  between fields).
- Labels: `--sumi-2`, 13px, medium weight, associated via `<label for>` (not floating grey text).
- Optional inline help under inputs in `--sumi-3`, 12px.
- Section headings ("Slot details") keep Mincho with a hairline separator and tight margin to first field.

## 2. Inputs (FlowInput and friends)
- Height ~40px (44px touch on mobile), padding 10–12px horizontal.
- Background `--paper-deep` (dark) / `--paper-2` (light); 1px hairline `--line`; radius 8px;
  placeholder `--sumi-4`.
- States: hover (border `--sumi-3`), focus (border + 2px ring `--take`, keyboard-visible), error
  (ochre/destructive border + message), disabled (reduced opacity, no hover).
- Same for select, textarea, number. No browser-default styling anywhere.

## 3. Buttons (FlowButton variants + sizing discipline)
- Variants: **primary** (filled `--take`), **secondary** (outline/hairline), **ghost** (text-only),
  **destructive**. Sizes: sm (32px), md (40px).
- **Size to content** — never full-width except a single primary action on mobile forms. Fix
  "Search", "Retry", "Create slot", "Check availability" (currently inconsistent — some huge, some invisible).
- One primary action per view; back-links ("Back to clients") are ghost with a chevron, not a
  prominent white pill that outweighs the page title.
- Icon+label spacing 8px; icons from the icon system, vertically centered.

## 4. Date/time UX — kill raw ISO strings (critical)
- `/admin/schedule/new` asks for "Start (UTC)" as a raw text input (`2025-06-10T09:00:00Z`). Replace with:
  - date picker + time picker (or combined) in the studio's local timezone, converting to UTC at the boundary;
  - end time defaulting to start + typical duration (e.g. 60 min) with a duration display;
  - clear tz hint ("Studio time — Europe/Kyiv") instead of forcing UTC mental math.
- Store UTC as before; presentation-layer only. No domain change.

## 5. GUID elimination sweep (extends addendum #2)
- Audit ALL admin pages for raw GUID inputs. Confirmed: Bookings filter, New booking (client + slot),
  Gamification filter (client). Replace each with:
  - client picker: search by name/email (reuse CRM search handler), select from results;
  - slot picker: select from upcoming slots (title + local time), not a GUID.
- A studio admin must never see, type, or paste a GUID anywhere in the UI.

## 6. Tables (FlowDataGrid skin)
- Header: one row, uppercase 11–12px `--sumi-3` Mincho eyebrow, single hairline under the header —
  NOT individual dark blocks per header cell (current Products table).
- Rows: hairline separators, hover tint, comfortable 12–14px cell padding.
- Empty state inside the table area: message + relevant primary action ("No products found" + New product).

## 7. Sidebar polish
- Hover (subtle `--paper-1`/tint), active = `--take-lo` fill + 3px `--take` accent bar on the left edge + `--take` text/icon.
- Consistent icon size (18px) and 12px icon→label gap; item height ~40px.
- Group separators (hairline + small gap) between module groups; Settings pinned at bottom is fine.
- Sidebar width ~240px; labels never wrap.

## 8. Error/empty/forbidden states (extends addendum #6)
- "Something went wrong" (Settings) uses the washi state-panel: title, one-line cause if known, a
  real action (Retry sized to content, link back to workspace). Status chips ("Error", "Forbidden")
  become washi badges, not raw text.

## 9. Header strip
- Email chip + Sign out + theme toggle in the top bar look default; restyle as quiet ghost controls
  (hairline chip, ghost button) so the studio name stays the visual anchor.

## Process
- Implement at component level first (FlowField, FlowInput, FlowButton, FlowDataGrid skin, state
  panels), THEN sweep pages: Schedule/new, Bookings, Gamification, Memberships, Shop, CRM,
  Notifications, Settings.
- Verify against both themes; dark contrast meets AA (addendum #1).
- Render-check at 1440px and 390px; forms must not exceed max-width on desktop and stay usable on mobile.
- Presentation-only — no domain logic changes.

## Acceptance criteria
- No full-width inputs on desktop; all forms ≤ 640px.
- No raw GUID or raw ISO-datetime input anywhere in admin.
- All buttons follow the variant/size system; no full-bleed secondary buttons.
- Tables have a single coherent header row.
- Sidebar has hover/active/focus states with the `--take` accent.
- Keyboard focus visible on every interactive control.
- Both themes pass AA contrast on form labels, placeholders, table text.
