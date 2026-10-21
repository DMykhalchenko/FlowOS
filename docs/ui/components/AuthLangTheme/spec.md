# AuthLangTheme — spec

| field | value |
|---|---|
| **Type** | `AuthLangTheme` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/AuthLangTheme.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §9 — light + dark, one law |
| **Vocabulary** | *(chrome control)* |
| **Board** | `canvas/SignInMore.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

The auth funnel's utility cluster: [`FlowLanguageSwitcher`](../FlowLanguageSwitcher/spec.md) (`Separated="true"`) with the theme toggle stacked **directly under** it, ~6px gap, both centred on the switcher's own middle (near the `EN|UA` separator). One unit, one position, on **every** auth page.

## Why this is a component and not two controls

Until #3850 the two controls lived in two different places: the switcher in each page's `.auth-util` row (low, near the dock) and the theme toggle top-right of the card, owned by `AccountLayout` — except on `/account/sign-in`, which stacked them (owner ruling #2656) and made `AccountLayout` suppress its own copy for that one route. Each page read fine in isolation; navigating sign-in → forgot-password made the toggle jump from the bottom of the card to the top-right corner (#3850, reported off a live staging reset-password flow, independently reproduced by a second session).

Owner ruling (#3850): the **stack is the norm**, not sign-in's exception. `AccountLayout` no longer renders a toggle at all, so the suppress-list — and the class of staleness bugs it kept producing (#2674 across the prerender→interactive transition, #4042 across enhanced navigation) — is gone with it.

## API

One optional parameter, `Inline` (#6693): a single row (language | theme) instead of the stack, used by the public bar (`LandingLayout`), where the theme carrier is `<html>` alone. In the `Inline` row (#6883) the three public-bar controls share the entry key's grid: language pair, theme toggle and `.lp-nav-key` are each a **44px-tall** box, glyphs **22px**, 8px radius, 4px gap. The toggle is `--take-ink` with a `--take-lo` hover/press wash (it was a 32px round `--sumi` button with a 20px glyph); the language pair stays text, with the active language `--sumi` and the other `--sumi-2` so the active state still reads, each option stretched to the full 44px for the hit area. The stack variant used by the auth funnel is unchanged. Otherwise self-contained. Composed inside a page's existing `.auth-util` row as its **only child**, which is what keeps app.css's `.auth-util:has(> :only-child) { justify-content: center }` centring rule in effect.

```razor
<div class="auth-util">
    <AuthLangTheme />
</div>
```

## Behaviour

- **Static-SSR, no circuit.** The toggle is a plain `<button data-theme-toggle>` driven by the delegated `app.js` listener (`flowosTheme`), not by Blazor. This is why the auth funnel does **not** reuse [`FlowThemeSwitch`](../FlowThemeSwitch/spec.md), which resolves theme through `IJSRuntime` on first render and therefore needs an interactive component.
- Two glyphs, one shown per theme (`.att-to-dark` moon / `.att-to-light` theme-toggle), both `FlowIcon Decorative="true"` so they are `aria-hidden` and don't double-announce over the button's own `aria-label` (#2790).
- **One carrier, one rule (#4129).** `<html data-theme>` is the only element that carries a theme; no layout shadows it. The rule behind it is [`archetypes.md`](../../archetypes.md)'s: an explicit stored choice (`flowos-theme`) wins, and with no stored choice the default follows `prefers-color-scheme` — on the public surface exactly as everywhere else. Landing, auth and the signed-in shell therefore agree by construction, and neither navigating landing ↔ auth nor signing in can change the rendered theme. The `[data-public-surface]` marker and the forced washi-light it triggered for anonymous visitors (#1990/#2233/#2234) are **retired**: forcing light removed the landing ↔ auth flip by discarding the OS preference, which `<html>` was still carrying, so the same flip reappeared at login instead. The server reads the preference from the `flowos-theme` cookie, which `theme.js` rewrites with its resolved value on every load (a media query is unreadable server-side, so this echo is the only way the OS preference reaches first paint).
- The button paints 32×32 but its **hit area is 44×44** (a centred `::after` overlay), per the layout-ergonomics touch-target floor. The pre-#3850 sign-in copy was a bare 32×32 button — hit area equal to the glyph; consolidating the control into one component was the moment to fix it once rather than in seven places.

## Composition

- **Composes:** `FlowLanguageSwitcher` (`Separated="true"`), `FlowIcon` (`moon`, `theme-toggle`).
- **Composed inline by** `LandingLayout` — the public bar's language + theme controls (#6693, owner review 2026-09-30; `pages/index/spec.md` §3.1). The one-badge cycle switcher it used before read as a label, not a control.
- **Composed by:** every `AccountLayout` page that offers locale/theme control — [`sign-in`](../../pages/account/sign-in/spec.md), [`forgot-password`](../../pages/account/forgot-password/spec.md), [`reset-password`](../../pages/account/reset-password/spec.md), [`verify-email`](../../pages/account/verify-email/spec.md), [`sign-out`](../../pages/account/sign-out/spec.md), [`tenant-unavailable`](../../pages/account/tenant-unavailable/spec.md), [`complete-facebook-signup-form`](../../pages/account/complete-facebook-signup-form/spec.md).
- **Deliberately NOT composed by** the three surfaces that want no theme control at all (#2683, extended to `/activate` by #3850): [`/onboarding/*`](../../pages/onboarding/host/spec.md) and [`/activate`](../../pages/activate/spec.md) — authenticated, focused, mid-flow — and [`/error/*`](../../pages/error/404/spec.md), dead-end failure surfaces. They render neither the switcher nor the toggle. Before #3850 those pages were *carve-outs from* a layout-owned toggle; now they are simply pages that don't compose this component, which is the same result with no suppress-list to keep in sync.

## Discrepancies / backlog

- `/account/register` is a pure redirect to `/account/sign-in?mode=register` (`RegisterPage.razor` renders no markup), so it composes nothing — nothing to align there.
