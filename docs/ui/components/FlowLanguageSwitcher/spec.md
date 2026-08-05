# FlowLanguageSwitcher — spec

| field | value |
|---|---|
| **Type** | `FlowLanguageSwitcher` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowLanguageSwitcher.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §9 |
| **Vocabulary** | *(chrome control)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

OS-style language cycle — shows the **active** language as a short badge and cycles to the next on click (`en` ↔ `uk`). A native `<form method="post" action="/culture/set">` with a `returnUrl`, so it works without JS.

## API

No parameters — self-contained (reads `CultureInfo.CurrentUICulture`, posts the next culture).

## Behaviour

- **Badge label decoupled from culture code:** `uk` is the submitted ISO value, but the badge reads **`UA`** (Ukrainian); English = `EN`.
- `title` shows `Current → Next` native names (Українська / English); `aria-label` states the active language.
- Cycles the `Cultures` list; `returnUrl` round-trips back to the current page after the POST.

## Composition

- **Composed by:** auth chrome, top-bar (Вигляд moved out of settings entirely per decision #2132 — `AppearanceSettingsBody` was the settings-surface composer and has since been deleted).
- **On the public surface, `LandingLayout` composes it — once, for every page it wraps** (#3600, `.lp-lang-tray`); pages under that layout must not add their own. It is therefore the *only* locale control an anonymous visitor has, which is what makes its placement load-bearing: the tray is `position: fixed` at `z-index: 20`, and a page with its own top chrome both has to lose to it in the stacking order and keep its own controls out of its ~50px corner. Shipping it at an equal index left the homepage — the page that used to own this control — unable to switch language at all (#3614). Rules in [`../../page-canon.md`](../../page-canon.md) → *Layout-selection matrix*; guarded live by the `locale-switcher-reachable-on-every-public-page` claim, since neither failure is observable to a component test.

## Discrepancies / backlog

- Two-culture cycle (`en`/`uk`); if more languages are added, a cycle button becomes unwieldy → consider a picker (`FlowSelect` custom listbox) beyond ~3. (#1884)
- **WCAG AA contrast fix (#3393)** — `.flow-lang-opt` (the `--sep` variant's off-state option, e.g. sign-in's `EN | UA`) used `--sumi-4` — 1.78:1 light / 2.04:1 dark, far under 4.5:1. Re-pointed to `--sumi-2`; hover moved from plain `--take` to `--take-ink` for the same reason.
