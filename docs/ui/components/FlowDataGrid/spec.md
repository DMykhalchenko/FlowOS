# FlowDataGrid — spec

| field | value |
|---|---|
| **Type** | `FlowDataGrid<TItem>` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowDataGrid.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §10 (large lists) · §0/§2 (lines not boxes) |
| **Vocabulary** | *(admin table)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

> ⚠ **Slated for withdrawal (#2473).** This component exists only to render **admin lists**, and the `/admin/*` exception that justified them is retired (page-canon §6): every management list becomes a **feed cell** (drum + `FlowCard` + item-open). When the last consumer folds, this component is **dead code and must be deleted**, not left as a zombie primitive for someone to "reuse" (#2469). Consumers today: 7 admin pages.
>
> Keep it correct while it is alive; do **not** invest in it (no new states, no mockup, no new API).

Admin tabular grid for **unbounded tenant data** (client/booking/payment lists) — wraps `RadzenDataGrid` with washi styling + paging/virtualize (§10). For dense back-office tables where a feed drum isn't the right read.

## API

`@typeparam TItem`. Data/columns/paging passed through (Radzen-based). Give rows a stable `@key`.

## Behaviour (§0/§2)

- **Rows separated by hairline bottom-borders / tone**, **not** a boxed table grid (no cell borders/fills). Header = quiet tone. Selected row = raised tone. Primary row-actions = take colour only (accent C); no full-width buttons.
- **Virtualize / paging** for large tenant data (§10). Horizontal overflow → a scroll wrapper (`overflow-x: auto`, shipped #2022 — the old 390px shop-grid overflow is fixed).

## Composition

- **Composed by:** admin lists (shop products/orders, payments, CRM) where a table beats a feed.

## Discrepancies / backlog

- ~~Built on Radzen chrome — strip default grid borders/zebra to washi (lines + tone only, no boxes). Fix the 390px horizontal overflow (add scroll wrapper).~~ **RESOLVED (#2022)** — `wwwroot/css/app.css:1404-1416` gives the grid `overflow-x: auto` + `border: none` (the scroll wrapper), and `:1445-1448` tones every row uniformly to `--paper-1` (no zebra, no cell borders), verified (canon-rot sweep #2460). Distinct from the feed drum — use the grid only for dense back-office. (#1888)