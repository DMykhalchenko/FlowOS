# Frontend Testing Spec (Web + iPhone/iPad)

Trace ID: TRC-FE-TESTING-001

## Tiers

| Tier | Project | What it tests | Gate |
|------|---------|---------------|------|
| Component (bUnit) | `tests/Component/FlowOS.Tests.Component` | Blazor component logic, CSS guards, layout | `fast` / `ci` |
| E2E (Playwright) | `tests/UI/FlowOS.UI.E2E.Tests` | Sign-in flow, navigation, booking, WCAG, touch targets, visual regression | `RequiresE2E` category (separate CI job) |
| Lighthouse CI | `lighthouserc.js` | LCP, CLS, INP on mobile profile for public pages | `workflow_dispatch` / pre-release |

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
# 1. Start the app
cd D:\Business\FlowOS
. ./scripts/tooling/activate.ps1
# (or use your preferred local-up command)

# 2. Install Playwright browsers once
pwsh tests/UI/FlowOS.UI.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium webkit

# 3. Run all E2E tests
$env:FLOWOS_E2E_BASE_URL = "http://localhost:5000"
$env:FLOWOS_E2E_EMAIL    = "you@example.com"
$env:FLOWOS_E2E_PASSWORD = "your-password"
dotnet test tests/UI/FlowOS.UI.E2E.Tests --filter "Category=RequiresE2E" -v normal

# 4. Refresh visual baselines
$env:FLOWOS_E2E_UPDATE_SNAPSHOTS = "1"
dotnet test tests/UI/FlowOS.UI.E2E.Tests --filter "Category=RequiresE2E&FullyQualifiedName~VisualRegressionTests"
```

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

Runs on `workflow_dispatch` only (pre-release gate). Mobile emulation: iPhone 15 viewport.

| Metric | Threshold | Severity |
|--------|-----------|----------|
| LCP | ≤ 2 500 ms | error |
| CLS | ≤ 0.1 | error |
| INP | ≤ 200 ms | error |
| FCP | ≤ 1 800 ms | warn |
| Accessibility score | ≥ 0.9 | warn |

Audited URLs: `/`, `/p/demo`, `/s/demo/classes`.

## CI workflow — `.github/workflows/e2e.yml`

| Job | Trigger | Tests run |
|-----|---------|-----------|
| `smoke` | PR touching `src/Web/**` or `tests/UI/**` | `NavSmokeTests` + `SignInTests` |
| `matrix` | Push to `main` or `workflow_dispatch` | Full `RequiresE2E` suite |
| `lighthouse` | `workflow_dispatch` only (after `matrix`) | Lighthouse CI |

**Prerequisites for the `matrix` job:**
- Repository secrets: `FLOWOS_E2E_EMAIL`, `FLOWOS_E2E_PASSWORD`, `FLOWOS_E2E_TEST_SLUG`
- `appsettings.Testing.json` in `src/Web/FlowOS.Web/` must configure the app to start without external services (Telegram webhook, Google OAuth, etc.). Pending: tracked in the CI setup phase.

## `dev.ps1` changes

`Category!=RequiresE2E` was added to the unit/ci test filter so E2E tests do not run during `fast` or `ci` stages.
