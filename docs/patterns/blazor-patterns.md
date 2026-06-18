# Blazor Patterns

Trace ID: TRC-PATTERN-BLAZOR-001


## Purpose

Define UI composition boundaries for FlowOS custom website and admin/client areas.

## Core Rules

- keep business logic out of components
- components call application endpoints/services only
- domain rules remain in module application/domain layers
- separate public site, client area, and admin area concerns

## Composition Pattern

- use feature-oriented pages per module area
- keep shared UI primitives in common component libraries
- prefer explicit view models over direct entity binding
- do not use modal dialogs as default workflow containers
- avoid dropdown-first interaction design when clearer controls are possible

## Styling Pattern

- keep styles in dedicated stylesheet file(s) per feature/component area
- avoid scattered inline styles in Razor markup
- keep reusable design tokens (colors, spacing, typography) centralized
- organize styles for maintainability (for example: `site`, `landing`, `admin`, `components`)
- include theme tokens/variables for both light and dark themes
- keep responsive rules explicit for key breakpoints and component states

## Validation Pattern

- UI validates for UX feedback
- server-side/application validation is the source of truth
- map validation errors into consistent UI messages

## State and Data Pattern

- avoid global mutable state for tenant/business data
- load tenant-scoped data per request/context
- protect privileged admin actions with authorization checks

## Radzen Component Library

Radzen Blazor is used exclusively in the admin and client areas. It is not used on the public website.

**Usage rules:**
- Always wrap Radzen components in FlowOS wrapper components (`<FlowDataGrid>`, `<FlowInput>`, etc.) rather than using Radzen components directly in page code. Wrappers apply design token overrides centrally.
- Override Radzen styles only via CSS custom property injection in `radzen-theme.css`. Never patch Radzen markup or source.
- Do not use Radzen built-in theme presets — FlowOS design tokens are the single source of truth.
- When a Radzen component cannot be token-overridden to match the design spec, replace it with a custom component and add a comment: `// Workaround: Radzen <Component> does not support X — replaced with custom implementation`.
- Keep Radzen version pinned; upgrade explicitly with a changelog review. Radzen API changes may silently break token overrides.
- Current pin: `Radzen.Blazor` `10.4.7` in `src/Web/FlowOS.Web/FlowOS.Web.csproj`; wrapper and token override changes must be reviewed against that package version.

**Radzen IS NOT used for:**
- Public website, landing pages, or any page with custom brand motion requirements
- Any component where FlowOS brand differentiation demands unique shape or behaviour beyond token overrides

## Adaptive Island Navigation

`MainLayout.razor` uses a **floating horizontal dock** (`flow-nav-island`) fixed to the bottom-center of the viewport for studio-staff navigation on desktop (≥761px). On mobile (≤760px) the existing bottom-nav bar takes over.

### Key invariants

- **Order never changes at runtime.** `StaffNavItems` is a `static readonly` list; only the visible/overflow boundary shifts per breakpoint.
- **C# is viewport-blind.** No `IJSRuntime` interop, no resize events, no `_isOverflowed` state. The breakpoint logic lives entirely in `app.css`.
- **Priority classes encode position.** Each island button carries `nav-prio-N` (1-based) on the primary island and `nav-ovf-N` on the overflow panel copy. CSS media queries show/hide the correct set:
  - ≥1440px: prio 1–9 visible, ovf 10–11 shown
  - 1024–1439px: prio 1–6 visible, ovf 7–11 shown
  - 761–1023px: prio 1–5 visible, ovf 6–11 shown
- **Overflow via `<details>`/`<summary>`.** No JS open/close state. Browser manages the toggle natively; the panel closes on Blazor navigation because component re-render regenerates the DOM node, resetting `open`.
- **DOM duplication is intentional.** Each staff item appears twice — once with `nav-prio-N`, once with `nav-ovf-N`. CSS hides one set per breakpoint. Changing order requires editing only `StaffNavItems[]`.

### Floating panel ("phantom tier") effect

The overflow panel is positioned `bottom: calc(100% + 10px)` relative to the ⋮ button, creating a transparent gap between the island and the panel. This gap is the page content showing through — no special overlay needed. The panel slides in via a short `@keyframes nav-overflow-in` (opacity + translateY) for perceived depth.

### Hysteresis

Pure CSS media queries do not support hysteresis (different enter/exit thresholds). The discrete breakpoints above are jitter-free in practice; if continuous-resize flicker is observed at a boundary, a small `ResizeObserver`-based Blazor interop can be added — but is not currently needed.

## App-Shell Layout — Master-Detail Pattern

> Reference implementation: `ClientListPage.razor` (CRM). Issue #1351.

### Invariant: app behaviour, not OS cosmetics

FlowOS admin pages target **app behaviour** — viewport-filling workspace with independently scrolling zones. They do **not** imitate a desktop OS: no fake window frames, no drag-to-move, no minimise/maximise, no desktop metaphors. The correct reference is GitHub Projects (zonal layout, detail beside list), not macOS.

### Three-zone shell

Use `FlowAppView` for any admin page with a list + selectable detail:

```razor
<FlowAppView InspectorOpen="@(_selectedId.HasValue)"
             InspectorOpenChanged="@CloseInspector"
             MasterLabel="…"
             InspectorLabel="…">
    <Toolbar>…</Toolbar>
    <Master>…</Master>
    <Inspector>…</Inspector>  @* null = no inspector column *@
</FlowAppView>
```

| Zone | Responsibility | CSS class |
|------|---------------|-----------|
| Toolbar | Breadcrumb title + search + primary action — all in one row | `flow-app-toolbar` |
| Master | Scrollable list; rows are clickable (not a "View" button) | `flow-app-master` |
| Inspector | Detail panel; host page controls empty/loaded/error states | `flow-app-inspector` |

**Layout:**
- Shell: `height: 100dvh; overflow: hidden` — page does not scroll; zones scroll independently.
- Desktop (≥760px): CSS Grid `1fr clamp(300px, 30%, 420px)` when `.has-inspector` present.
- Mobile (<760px): inspector is a `position:fixed` bottom sheet that slides up from `translateY(100%)` to `translateY(0)` on `.inspector-open`.

### Deep-link via query param

Selection state lives in the URL, not only in component memory. This preserves deep-link, F5, and back-button behaviour without a separate route.

```csharp
// Row clicked — update URL (replace: true keeps history clean)
Navigation.NavigateTo(
    Navigation.GetUriWithQueryParameter("id", clientId.ToString()), replace: true);

// Close inspector — clear the param
Navigation.NavigateTo(
    Navigation.GetUriWithQueryParameter("id", (string?)null), replace: true);

// Deep-link read on init — [SupplyParameterFromQuery] drives OnParametersSetAsync
[SupplyParameterFromQuery(Name = "id")]
public Guid? Id { get; set; }
```

Use `replace: true` so the browser back button goes back to the page the user navigated *from*, not to a previous selection state within the same view.

### Removing old detail routes

When migrating a module to master-detail, **delete the `/detail/{id}` route page entirely**. Do not keep it as a redirect — it creates a dead code path and confuses the router.

### Inspector empty state

When nothing is selected, render a hint (`.flow-inspector-hint`) inside the Inspector slot — never an empty `<aside>`. The column must always communicate its purpose.

### Migrating new modules

1. Identify the list page + detail page.
2. Audit detail complexity. If detail is heavily multi-tab or contains embedded lists > 400px wide, discuss with UX before forcing it into an inspector.
3. Merge list + detail into one page file. Move detail logic into `_inspector*` fields.
4. Delete the old detail route page.
5. Add `ClientList.SelectClientHint` and `ClientList.ListAria` localisation keys.
6. Existing list handler tests and domain tests are unchanged (pure UI migration).

## Create/Edit Form Shell — FlowCreatePanel Pattern

> Reference implementation: `CreateClientPage.razor` (CRM). Issue #1361.

### Invariant: same workspace, focused form

Create and edit pages are part of the same workspace as `FlowAppView` pages. They use the same `height: 100dvh; overflow: hidden` shell so navigation feels like moving within a workspace, not loading a new document. There is no master list and no inspector — only a Toolbar (back link + title) and a centred form body.

### Two-zone shell

```razor
<FlowCreatePanel Title="@Localizer["CreateClient.Title"]"
                 ParentLabel="@Shared["Nav.Crm"]"
                 ParentHref="/admin/crm">
    @* form content — max-width:640px applied by FlowCreatePanel *@
    <section class="flow-panel" aria-label="…">
        <EditForm …>…</EditForm>
    </section>
</FlowCreatePanel>
```

| Zone | Responsibility | CSS class |
|------|---------------|-----------|
| Toolbar | Back link (top-left, ghost) + page `h1` title | `flow-create-toolbar` |
| Body | Scrollable, centred, `max-width: 640px` | `flow-create-body` / `flow-create-form` |

**Back link** is a native `<a href="@ParentHref">` with `flow-button flow-button-ghost` classes — not a `FlowButton` — so middle-click, right-click, and screen-reader link semantics work correctly. The back link is always **top-left** (never top-right, which is a mobile HIG violation).

### Form body rules

- `max-width: 640px` is enforced by `.flow-create-form` — never add it to individual fields.
- Full-width on mobile (≤640px); centred with surrounding whitespace on desktop.
- Primary submit button at the end of the form it concludes (reading flow).
- No unsaved-changes confirmation dialog unless the form has expensive async side-effects.

### When NOT to use FlowCreatePanel

- Multi-step wizards with 4+ steps — use dedicated route per step with Back/Next navigation.
- Inline forms inside an inspector (edit-in-place) — keep them in the inspector panel directly.
- Forms wider than 640px (e.g. content body editor) — use a full-page route without the shell.

## Anti-Patterns

- booking/payment/gamification rules inside Razor components
- direct cross-module data mutations from UI
- bypassing application command/query boundaries
- large unstructured style blocks mixed with component logic
- UI that works only on desktop or only in one theme
- modal-driven flows for core user tasks
- excessive dropdown usage that harms discoverability or mobile usability
