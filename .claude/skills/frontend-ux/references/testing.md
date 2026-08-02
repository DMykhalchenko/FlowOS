# Frontend Testing

Source: frontend-testing-spec.md (TRC-FE-TESTING-001)
Status: SETTLED. All tiers implemented.

---

## Test tiers

| Tier | Project | What it tests | Gate |
|------|---------|---------------|------|
| Component (bUnit) | `tests/Component/FlowOS.Tests.Component` | Blazor component logic, CSS guards, layout | `fast` / `ci` |
| E2E (Playwright) | `tests/UI/FlowOS.UI.E2E.Tests` | Sign-in flow, navigation, booking, WCAG, touch targets, visual regression | `pwsh ./dev.ps1 e2e` |
| Lighthouse CI | `lighthouserc.js` | LCP, CLS, INP on mobile profile for public pages | Manual / pre-release |

## Device matrix for E2E

| Profile | Engine | Viewport | Touch |
|---------|--------|----------|-------|
| `Desktop` | Chromium | 1280 × 720 | no |
| `IPhone15` | WebKit | 390 × 844, DPR 3 | yes |

Both profiles tested in `Light` and `Dark` colour schemes where relevant.

## Assertion families (from ux-foundation §6)

- **Atom**: size/padding match tokens; every declared state renders; AA contrast both themes; tap-target ≥ 44px on touch classes.
- **Molecule**: grouping provable (label↔control gap < inter-field gap); composition metrics hold; no full-width control on desktop; form ≤ 640px.
- **Organism**: placement law holds (primary action correct position; filter not the page hero; list precedes filter in hierarchy); reflow correct per class.
- **Ergonomic**: primary action within natural-reach zone on phone classes; pointer-frequent actions respect Fitts's Law on desktop; tap target ≥ 44px.
- **Connection (flow-line)**: hidden ends; never crosses text illegibly; survives reflow; **non-load-bearing test** (render with/without overlay → identical component metrics across matrix).

## E2E scenarios (all implemented)

| Suite | Key cases |
|-------|-----------|
| `SignInTests` | Page renders (Desktop + IPhone15); auth round-trip (Chromium + WebKit) |
| `BookingFlowTests` | Classes page + booking page load without server error (2 profiles); mobile booking completes without JS errors |
| `ClientSearchTests` | Client list loads after sign-in; search input accepts text; FlowClientPicker shows suggestions |
| `NavSmokeTests` | Public pages non-error; unauthenticated redirect to sign-in (8 routes × 2 profiles); authenticated nav smoke (6 admin routes × 2 profiles) |
| `AccessibilityTests` | axe-core WCAG AA — no critical/serious violations on 3 public + 3 auth pages × Light + Dark |
| `TouchTargetTests` | All interactive elements ≥ 44 × 44 CSS px on IPhone15 — covers button, a[href], input, select, textarea, [role=button], [role=link] |
| `VisualRegressionTests` | Pixel baseline comparison for landing, sign-in, dashboard, client-list, create-slot × 2 profiles × 2 themes = 20 baselines |

Auth-gated tests skip gracefully when `FLOWOS_E2E_EMAIL` / `FLOWOS_E2E_PASSWORD` are absent.

## Visual baselines

Stored in `tests/UI/FlowOS.UI.E2E.Tests/baselines/` as `{name}-{profile}-{theme}.png`.
First-run: baseline saved and test passes. Subsequent: file-size heuristic (> 5% difference fails).
Regenerate: `$env:FLOWOS_E2E_UPDATE_SNAPSHOTS = "1"` then `pwsh ./dev.ps1 e2e`.

## Lighthouse CI thresholds

Mobile emulation: iPhone 15 viewport. Audited: `/`, `/p/demo`, `/s/demo/classes`.

| Metric | Threshold | Severity |
|--------|-----------|----------|
| LCP | ≤ 2 500 ms | error |
| CLS | ≤ 0.1 | error |
| INP | ≤ 200 ms | error |
| FCP | ≤ 1 800 ms | warn |
| Accessibility score | ≥ 0.9 | warn |

## Trait rules

- `[Trait("Category", "RequiresE2E")]` on every E2E class — excluded from `fast` and `ci` gates.
- `[Trait("Category", "RequiresDocker")]` on container tests — also excluded from `fast` and `ci`.
- Domain unit tests: synchronous, no mocks, no traits — run in every gate.

## Running locally

```powershell
# Install Playwright browsers once
dotnet build tests/UI/FlowOS.UI.E2E.Tests/FlowOS.UI.E2E.Tests.csproj
pwsh tests/UI/FlowOS.UI.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium webkit

# Set auth credentials (for auth-gated tests)
$env:FLOWOS_E2E_EMAIL    = "you@example.com"
$env:FLOWOS_E2E_PASSWORD = "your-password"

# Run full E2E suite (starts Podman Compose, runs tests, tears down)
pwsh ./dev.ps1 e2e

# Lighthouse CI
pwsh ./dev.ps1 local-up
lhci autorun   # requires: npm i -g @lhci/cli
pwsh ./dev.ps1 local-down
```

## Env vars

| Variable | Purpose |
|----------|---------|
| `FLOWOS_E2E_BASE_URL` | App under test (default `http://localhost:5000`) |
| `FLOWOS_E2E_EMAIL` | Studio-admin email for auth-gated tests |
| `FLOWOS_E2E_PASSWORD` | Studio-admin password |
| `FLOWOS_E2E_TEST_SLUG` | Tenant slug for booking tests (default `demo`) |
| `FLOWOS_E2E_TEST_SLOT_ID` | UUID of existing slot for BookingFlowTests |
| `FLOWOS_E2E_UPDATE_SNAPSHOTS` | Set `1` to regenerate visual baselines |
