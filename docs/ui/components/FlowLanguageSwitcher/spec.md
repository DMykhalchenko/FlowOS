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

- **Composed by:** auth/landing chrome, top-bar (Вигляд moved out of settings entirely per decision #2132 — `AppearanceSettingsBody` was the settings-surface composer and has since been deleted).

## Discrepancies / backlog

- Two-culture cycle (`en`/`uk`); if more languages are added, a cycle button becomes unwieldy → consider a picker (`FlowSelect` custom listbox) beyond ~3. (#1884)
