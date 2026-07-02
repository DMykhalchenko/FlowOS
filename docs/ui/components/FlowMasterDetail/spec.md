# FlowMasterDetail — spec

| field | value |
|---|---|
| **Type** | `FlowMasterDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowMasterDetail.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §2 — layout law · TRC-SHELL-001 |
| **Vocabulary** | *(layout primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | **ratified** (smith) — master=FlowFeed, VS-Code tone step |

The **layout law as a primitive** — narrow vs wide, decided by **CSS breakpoint only** (never a C# `IsMobile` branch, §9).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Master` | `RenderFragment` | — | The list column. |
| `Detail` | `RenderFragment?` | `null` | The detail pane. |
| `DetailOpen` | `bool` | `false` | Narrow: is the detail showing in place. |

## Behaviour (§2)

- **Narrow → single column:** the master list; opening an item shows the **detail in its place** (`DetailOpen`), back returns to the list.
- **The master is a `FlowFeed`** — the same perspective feed as everywhere («зараз» focus lit, rows scale + fade), just a bit wider in the master column. The **detail is the expanded feed-item** (§6: detail = same item expanded).
- **Wide → master-detail:** the feed master beside a **flexible detail** pane, divided by a **quiet TONE STEP** (the detail sits on a `--paper-2` step from the master's `--paper`; §2 boundaries by tone — **not** a gradient bar or divider line).
- Breakpoint is CSS/container-query only.

## Composition

- **Composed by:** admin list→detail pages (CRM, bookings), the calendar drill-in (wide), any list+detail surface.
- **Composes:** the caller's master + detail fragments.

## Discrepancies / backlog

- **Overlaps `FlowAppView`** (toolbar + master + inspector = FlowMasterDetail + a toolbar row). Consolidate: `FlowAppView` = `FlowMasterDetail` + `Toolbar` slot. (#1885)
- The "tonal fading separator" must be tone, not a hairline (§2). Verify. (#1885)
