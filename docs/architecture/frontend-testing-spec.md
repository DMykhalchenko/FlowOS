# Frontend Testing Spec (Web + iPhone/iPad)

Trace ID: TRC-FE-TESTING-001

## Tiers

| Tier | Project | What it tests | Gate |
|------|---------|---------------|------|
| Component (bUnit) | `tests/Component/FlowOS.Tests.Component` | Blazor component logic, CSS guards, layout | `fast` / `ci` |
| E2E (Playwright) | `tests/UI/FlowOS.UI.E2E.Tests` | Sign-in flow, navigation, booking, WCAG, touch targets, visual regression | `./dev.ps1 e2e` (Podman-orchestrated) |
| Lighthouse CI | `lighthouserc.js` | LCP, CLS, INP on mobile profile for public pages | Manual / pre-release (`lhci autorun`) |

## Component Tier — `tests/Component/FlowOS.Tests.Component`

### Stack

- **bUnit** 2.7.2 — Blazor component rendering and interaction
- **xUnit** — test runner (consistent with the full suite)
- Radzen services registered via `Services.AddRadzenComponents()` where required
- Runs in `fast` / `ci` gates — no container or browser required

### Gate Rule

Any PR that introduces a new `Flow*` component or a new page-level state variant (e.g., a forbidden, error, or empty-state panel) **must include a bUnit test in the same PR**. The test must cover the new render path and assert on the rendered markup (class names, attribute values, or visible text) — not just that the component renders without throwing.

### Test classes

| Class | Covers |
|-------|--------|
| `FlowWrapperComponentTests` | FlowButton, FlowInput (disabled/readonly/placeholder), FlowSelect, FlowCheckbox, FlowDataGrid (headers + empty-state), FlowIcon washi/SVG contract |
| `FlowSelectCssGuardTests` | `.flow-select` CSS: strips native chrome for iOS Safari (#898) |
| `FlowDataGridCssGuardTests` | `.flow-data-grid` overflow-x, `.flow-admin-page > *` min-width guard (#897, #938, #944) |
| `AdminFilterControlsGuardTests` | Source guards: FlowSelect in dropdowns, FlowClientPicker in client filters, FlowCheckbox in notification prefs, no form-post OAuth toggles (#935, #937, #939, #943, #983) |
| `LandingPageTests` | Landing page renders |
| `RedirectToSignInTests` | Unauthenticated routes redirect to sign-in |
| `MainLayoutTests` | Main layout renders |
| `DashboardRoutingTests` | Dashboard routing |
| `DashboardCreateStudioTests` | Create studio flow on dashboard |
| `ClientListPageTests` | Client list page |
| `ContentHubPageTests` | Content hub page |
| `CreateSlotPageTests` | Create slot page |
| `CreateContentPageTests` | Create content page |
| `MembershipPagesTests` | Membership pages |
| `NotificationsPageTests` | Notifications admin page (pending list, tenant isolation, forbidden state panel) |
| `AttendancePageTests` | Attendance page |
| `AuthProviderButtonsTests` | Auth provider buttons |
| `StudioSettingsPageTests` | Studio settings page |
| `ScheduleTimeFormatterTests` | Schedule time formatter |

**Status:** ✅ Done

## E2E Project — `tests/UI/FlowOS.UI.E2E.Tests`

### Stack

- **Microsoft.Playwright** — browser automation (Chromium + WebKit)
- **Deque.AxeCore.Playwright** — axe-core WCAG AA scanning
- **xUnit** — test runner (consistent with the rest of the suite)
- Trait `[Trait("Category", "RequiresE2E")]` on every class — excluded from `fast` and `ci` gates

### Browser profiles

| Profile | Engine | Viewport | Touch |
|---------|--------|----------|-------|
| `Desktop` | Chromium | 1280 × 720 | no |
| `IPhone15` | WebKit | 390 × 844, DPR 3 | yes |

Both profiles are tested in `Light` and `Dark` color schemes where relevant.

### Environment variables

| Variable | Purpose | Required for |
|----------|---------|--------------|
| `FLOWOS_E2E_BASE_URL` | App under test (default `http://localhost:5000`) | All tests |
| `FLOWOS_E2E_EMAIL` | Studio-admin account email | Auth-gated tests |
| `FLOWOS_E2E_PASSWORD` | Studio-admin account password | Auth-gated tests |
| `FLOWOS_E2E_TEST_SLUG` | Tenant slug for booking tests (default `demo`) | `BookingFlowTests` |
| `FLOWOS_E2E_TEST_SLOT_ID` | UUID of an existing slot for booking tests | `BookingFlowTests.BookingPage_Loads_WhenSlotIdProvided` |
| `FLOWOS_E2E_UPDATE_SNAPSHOTS` | Set to `1` to regenerate visual baselines | `VisualRegressionTests` |

Auth-gated tests **skip gracefully** (return without assertion) when credentials are absent.

### Running locally

```powershell
# 1. Install Playwright browsers once (after the first build)
dotnet build tests/UI/FlowOS.UI.E2E.Tests/FlowOS.UI.E2E.Tests.csproj
pwsh tests/UI/FlowOS.UI.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium webkit

# 2. (Optional) set auth credentials for auth-gated tests
$env:FLOWOS_E2E_EMAIL    = "you@example.com"
$env:FLOWOS_E2E_PASSWORD = "your-password"

# 3. Run the full E2E suite — starts Podman Compose, runs tests, tears down
./dev.ps1 e2e

# 4. Refresh visual baselines
$env:FLOWOS_E2E_UPDATE_SNAPSHOTS = "1"
./dev.ps1 e2e
```

`./dev.ps1 e2e` starts `compose.yaml` on port 8080, waits for `/health/ready`, runs all `[Trait("Category", "RequiresE2E")]` tests, and stops the stack — even when tests fail.

## Scenarios

### `SignInTests`

- `SignInPage_Renders_AndShowsEmailForm` — Desktop + IPhone15: title and email summary toggle are visible
- `SignIn_WithValidCredentials_RedirectsToDashboard` — Chromium/Desktop auth round-trip
- `SignIn_Mobile_WithValidCredentials_RedirectsToDashboard` — WebKit/iPhone15 auth round-trip

**Status:** ✅ Done (no baseline required)

### `BookingFlowTests`

- `ClassesPage_Loads_WithoutServerError` — Desktop + IPhone15 on `/s/{slug}/classes`
- `BookingPage_Loads_WhenSlotIdProvided` — Desktop + IPhone15 on `/s/{slug}/book/{id}`
- `BookingFlow_Mobile_CompletesWithoutJsError` — authenticated iPhone15 booking path, zero JS errors

**Status:** ✅ Done

### `ClientSearchTests`

- `ClientListPage_Loads_AfterSignIn` — Desktop, checks HTTP status
- `ClientListPage_SearchInput_AcceptsText` — Desktop + IPhone15, types in search box
- `ClientSelect_WithFlowClientPicker_ShowsSuggestions` — Desktop, fills FlowClientPicker

**Status:** ✅ Done

### `NavSmokeTests`

- `PublicPage_Returns_NonErrorStatus` — `/`, `/account/sign-in`, `/account/register` × 2 profiles
- `AuthenticatedPage_WhenUnauthenticated_RedirectsToSignIn` — unauthenticated navigation to 8 admin routes × 2 profiles
- `AuthenticatedPage_AfterSignIn_Loads` — authenticated nav smoke × 6 admin routes × 2 profiles

**Status:** ✅ Done

### `AccessibilityTests`

- `PublicPage_HasNo_WcagCriticalOrSeriousViolations` — `/`, `/account/sign-in`, `/account/register` × Light + Dark
- `AuthenticatedPage_HasNo_WcagCriticalOrSeriousViolations` — `/dashboard`, `/admin/crm`, `/admin/schedule/new` × Light + Dark

Fails on axe `critical` or `serious` impact — WCAG AA rule set.

**Status:** ✅ Done

### `TouchTargetTests`

- `PublicPage_AllInteractiveElements_Meet44pxTouchTarget` — `/`, `/account/sign-in`, `/account/register` on IPhone15
- `AuthenticatedPage_AllInteractiveElements_Meet44pxTouchTarget` — `/dashboard`, `/admin/crm`, `/admin/schedule/new` on IPhone15

Custom 44 × 44 CSS-pixel assertion covers `button`, `a[href]`, `input`, `select`, `textarea`, `[role=button]`, `[role=link]`. Filters out hidden/zero-size elements.

**Status:** ✅ Done

### `VisualRegressionTests`

Baselines stored in `tests/UI/FlowOS.UI.E2E.Tests/baselines/` as `{name}-{profile}-{theme}.png`.

| Page | Route | Profiles | Themes | Baselines |
|------|-------|----------|--------|-----------|
| landing | `/` | Desktop, IPhone15 | Light, Dark | 4 |
| sign-in | `/account/sign-in` | Desktop, IPhone15 | Light, Dark | 4 |
| dashboard | `/dashboard` | Desktop, IPhone15 | Light, Dark | 4 |
| client-list | `/admin/crm` | Desktop, IPhone15 | Light, Dark | 4 |
| create-slot | `/admin/schedule/new` | Desktop, IPhone15 | Light, Dark | 4 |

**Total: 20 baselines.**

First-run behaviour: if the baseline file is absent, the screenshot is saved and the test passes. Subsequent runs compare file size (heuristic: > 5% difference fails). Regenerate with `FLOWOS_E2E_UPDATE_SNAPSHOTS=1`.

**Status:** ✅ Infrastructure done — baselines are generated on first authenticated CI run. Commit them after the first `matrix` job passes.

## Lighthouse CI — `lighthouserc.js`

Run manually before a release. Mobile emulation: iPhone 15 viewport.

```powershell
# Requires lhci installed globally: npm i -g @lhci/cli
./dev.ps1 local-up
lhci autorun
./dev.ps1 local-down
```

| Metric | Threshold | Severity |
|--------|-----------|----------|
| LCP | ≤ 2 500 ms | error |
| CLS | ≤ 0.1 | error |
| INP | ≤ 200 ms | error |
| FCP | ≤ 1 800 ms | warn |
| Accessibility score | ≥ 0.9 | warn |

Audited URLs: `/`, `/p/demo`, `/s/demo/classes`.

### GitHub Actions pre-release gate

`.github/workflows/lighthouse-ci.yml` provides a `workflow_dispatch` step. Start the
app first (locally or point to a staging URL), then trigger the audit:

```powershell
# Against a local stack
./dev.ps1 local-up
gh workflow run lighthouse-ci.yml -f base_url=http://localhost:5000
./dev.ps1 local-down

# Against staging
gh workflow run lighthouse-ci.yml -f base_url=https://staging.example.com
```

The workflow installs `@lhci/cli`, runs `lhci autorun` with `LHCI_BASE_URL` set to the
provided URL, and uploads the report as a GitHub Actions artifact (retained 30 days).
The run **blocks the release** if any `error`-severity threshold is breached (LCP, CLS, INP).

`lighthouserc.js` reads `LHCI_BASE_URL` at runtime; local runs default to
`http://localhost:5000`.

## `dev.ps1` integration

E2E tests run entirely under Podman — no GitHub Actions required.

| Stage | Command | What it does |
|-------|---------|--------------|
| E2E | `./dev.ps1 e2e` | Restore → Build → start `compose.yaml` → wait for health → run `RequiresE2E` → stop stack |
| Local stack only | `./dev.ps1 local-up` / `local-down` | Start/stop without running tests |

The `fast` and `ci` stages exclude `RequiresE2E` via `--filter "Category!=RequiresContainer&Category!=RequiresE2E"` so tests that require a running app do not fail normal builds.
