# FlowFeedToolbar — spec

| field | value |
|---|---|
| **Type** | `FlowFeedToolbar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedToolbar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — feed toolbar |
| **Vocabulary** | *(feed chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Sits between the ring and the drum, **only when the feed has items**. A tonal plate (`--paper-1`) holding, left→right: the **scroll-mode switch** (по одному / вільно — canon Switch §2) · **adaptive search** · **«Створити»** (creator feeds only). No title header — the active group is already named in the ring.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `AllowsCreate` | `bool` | `false` | Creator feed → show «Створити». |
| `IsHost` | `bool` | `false` | Host vs teacher create-sheet variant. |
| `ScrollFree` / `ScrollFreeChanged` | `bool` | `false` | Scroll-mode switch (по одному ↔ вільно). |
| `SearchText` / `OnSearch` | `string?` | — | Search value + handler. |
| `OnCreateType` | `EventCallback<string>` | — | Chosen event type from the create-sheet. |
| `SearchPlaceholder`, `CreateLabel`, `ByOneLabel`, `FreeLabel`, `ConfirmLabel`, `ResetLabel`, `HostHint`, `TeacherHint` | `string` | — | Labels (i18n-free component). |

## Behaviour (§6a)

- **Adaptive search:** consumer feeds → full line-field + no «Створити». Creator feeds → search **collapses to an icon** (bar is crowded by «Створити»); tap **expands it across the bar** with a ✓ confirm (✕ resets).
- **«Створити»** opens a **role-specific bottom-sheet** of event types (Заняття · Серія · Майстер-клас); host sheet shows «зал + викладач», teacher omits it.
- Empty feeds carry **no toolbar** (only the assist drum).

## Composition

- **Composes:** the canon Switch, search line-field, `FlowButton` («Створити»).
- **Composed by:** `FlowFeed` (between ring and drum).

## Discrepancies / backlog

- Search is a plain field — align to the ratified `FlowLineField` search variant (leading icon). (#1886)
