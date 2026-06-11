# Component System

Sources: component-catalog.md (TRC-UI-BLUEPRINT-001), ui-system-spec.md (TRC-UI-SYSTEM-001)
Status: SETTLED names and values. Full washi-themed atoms are a build task.

---

## Component families

| Family | Components |
|--------|-----------|
| Shell | `FlowAppShell`, `FlowTopBar`, `FlowSidebar`, `FlowBreadcrumbs`, `FlowTenantSwitcher`, `FlowUserMenu` |
| Public | `PublicNav`, `HeroSection`, `SectionBlock`, `PublicButton`, `PublicBookingCta`, `ClassCard`, `InstructorCard`, `Footer` |
| Data | `FlowDataGrid`, `FlowTableToolbar`, `FlowPagination`, `FlowFilterBar`, `FlowSearchBox`, `FlowEmptyState` |
| Forms | `FlowForm`, `FlowInput`, `FlowSelect`, `FlowDatePicker`, `FlowValidationSummary`, `FlowFieldError` |
| Actions | `FlowButton`, `FlowIconButton`, `FlowSplitAction`, `FlowConfirmAction` |
| Feedback | `FlowAlert`, `FlowToast`, `FlowInlineStatus`, `FlowLoadingState`, `FlowSkeleton`, `FlowErrorState` |
| Navigation | `FlowTabs`, `FlowSegmentedControl`, `FlowMobileNav`, `FlowDrawerNav` |
| Cards | `FlowSummaryCard`, `FlowMetricCard`, `FlowBookingCard`, `FlowMembershipCard`, `FlowPaymentStatusCard` |

Naming: shared primitives use `Flow` prefix. Public site components use explicit public names. Component names describe UI responsibility, not module internals.

## State contract

Every reusable component supports the states it can naturally display:
- `loading` — async in-flight
- `empty` — no data, with message + relevant action
- `disabled` — not operable, reason communicated
- `readonly` — visible but not editable
- `validation error` — field-level error + icon + text
- `permission denied` — not accessible to this user
- `destructive confirmation` — confirm required; copy names resource and consequence
- `success / failure feedback` — post-action result

Do not omit states for later; build all applicable ones as the component is created.

## Washi values by component

### FlowButton

| Variant | Background | Text | Border | Extra |
|---------|-----------|------|--------|-------|
| primary | `--take` | `--ink-on-take` | none | `box-shadow: 0 4px 16px var(--take-glow)` |
| secondary | transparent | `--sumi-2` | 1px `--line-1` | hover: `--sumi`, border stronger |
| ghost | transparent | `--sumi-2` | none | hover bg `--paper-1` |
| destructive | transparent | `#a8472f` / `#c25a40` | 1px same | confirmation required |
| disabled | `--paper-deep` | `--sumi-3` | none | no glow, no pointer |

Sizes: sm (h 32, pad 0 14, text 13) · md (h 40, pad 0 20, text 14) · lg (h 48–52, pad 0 28, text 15–16, mobile CTA).
Radius `--r-md`. Primary is never neon and never full-bleed slab — mobile CTA is full-width but height-bounded with glow.

### FlowInput / FlowSelect

- Background: `--paper-2`
- Border: 1px `--line-1`; focus border `--take`
- Radius: `--r-sm`
- Text: `--sumi`; placeholder: `--sumi-4`
- Label: Body-sm, `--sumi-2`; field error: destructive colour + icon + text

### FlowField (molecule: label + input + error)

- label → control gap: `--sp-2` (tight pairing — less than the inter-field gap `--sp-5`)
- This proximity is provable and testable (molecule assertion)

### FlowDataGrid

- Header row, 1px `--line` hairlines between rows
- Row hover: `--paper-1` bg
- Cell padding: `--sp-3`
- Must carry loading / empty / error states explicitly

### Badges

| Type | Background | Text |
|------|-----------|------|
| published / active | `--take-lo` | `--take` |
| draft / neutral | `--paper-2` | `--sumi-3` (1px `--line` border) |
| scheduled / pending | `--ouchre-lo` | `--ouchre` |
| tier-trust | `--take-lo` | `--take` (1px `--take` border, `--take` dot) |
| streak | transparent | `--ouchre` (flame glyph) |
| delta (+240) | `--take-lo` | `--take` (num font) |

Tier-trust badge: earned trust signal; shows Щабель + total Довіра only, never raw ledger entries. 11px/500, radius `--r-pill`.

### Navigation

**Sidebar (admin)**: `--paper-deep` bg, 1px `--line` right edge. Nav item: 8–9px pad, radius `--r-sm`, text `--sumi-2`. Active: `--take-lo` bg, `--take` text, 2px left border `--take`, weight 500.

**FlowMobileNav (bottom tab, tenant mobile)**: sticky bottom, `--paper` with top hairline, 3–5 items max, icon (Medium tier 24px) + 10–11px label. Active item `--take`. Respect `env(safe-area-inset-bottom)`. Height: 49px content + inset.

**FlowTabs / FlowSegmentedControl**: active `--paper-1` bg + `--sumi` text; inactive `--sumi-3`. Prefer segmented over dropdown when ≤4 options.

### Decorative elements

- **Brush divider**: `height: 1px; background: linear-gradient(90deg, transparent, var(--line-1) 20% 80%, transparent)`
- **Section label tick**: `::before` 13–14px × 2px bar in `--take` before serif uppercase label
- **Washi grain**: SVG fractal-noise on every surface (::before pseudo). Light: opacity 0.5, multiply. Dark: 0.35, overlay. Mobile: baseFrequency ~0.75.
- **Hero sun-disc**: radial `--take-lo` glow behind avatars (woodblock motif)

## Radzen baseline

Decision of record (design-system.md): **Radzen is the baseline for admin/client; custom only for public/landing.**

Strategy: theme Radzen atoms under washi CSS parts + Flow wrappers. Simple atoms (button, textbox, select) are fully controllable via Radzen CSS parts. Complex components (datagrid, datepicker, scheduler) accept Radzen's internal structure and receive only surface theming. Placement is owned by your composition wrappers (molecules/organisms) — Radzen never dictates layout.

Washi theming = Radzen CSS parts → token variables. Not switching off Radzen without an ADR.

## Blazor conventions

FlowOS is **Blazor Server, `InteractiveServer` only** — no WebAssembly, no `InteractiveAuto`.

- State via per-module `I*AdminClient` services injected into pages (scoped service + cascading auth state). No Fluxor/Redux/SignalR hubs/browser-storage without an ADR.
- **Large lists**: use `Virtualize` or `FlowDataGrid` paging. Stable `@key` on repeated rows.
- **Lifecycle/disposal**: components holding a `Timer`, `DotNetObjectReference`, or JS-interop handle implement `IAsyncDisposable`.
- **Resilience**: app shell wraps content in `ErrorBoundary`. Pages still render their own forbidden / loading / empty states explicitly for expected conditions.
- **Render mode**: default `InteractiveServer`; do not annotate per-page `@rendermode` unless genuinely different.
- Null annotations are trusted — resolve tenant via cascading `Task<AuthenticationState>` as existing admin pages do.

## Dialog rules

- Modals are not primary workflow containers.
- Confirmation dialogs for destructive/irreversible actions only; copy names the resource and consequence.
- Multi-step workflows use dedicated pages or panels.
- On phones: modal flows as bottom sheets (slide-up, drag-dismiss). Centered dialogs only on ≥ tablet.
