# FlowDataGrid — spec

| field | value |
|---|---|
| **Type** | `FlowDataGrid<TItem>` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowDataGrid.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §10 (large lists) · §0/§2 (lines not boxes) |
| **Vocabulary** | *(admin table)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Admin tabular grid for **unbounded tenant data** (client/booking/payment lists) — wraps `RadzenDataGrid` with washi styling + paging/virtualize (§10). For dense back-office tables where a feed drum isn't the right read.

## API

`@typeparam TItem`. Data/columns/paging passed through (Radzen-based). Give rows a stable `@key`.

## Behaviour (§0/§2)

- **Rows separated by hairline bottom-borders / tone**, **not** a boxed table grid (no cell borders/fills). Header = quiet tone. Selected row = raised tone. Primary row-actions = take colour only (accent C); no full-width buttons.
- **Virtualize / paging** for large tenant data (§10). Horizontal overflow → a scroll wrapper (⚠ known 390px overflow on shop grids, sitemap).

## Composition

- **Composed by:** admin lists (shop products/orders, payments, CRM) where a table beats a feed.

## Discrepancies / backlog

- Built on Radzen chrome — strip default grid borders/zebra to washi (lines + tone only, no boxes). Fix the 390px horizontal overflow (add scroll wrapper). Distinct from `FlowFeed` (feed drum) — use grid only for dense back-office. (#1888)