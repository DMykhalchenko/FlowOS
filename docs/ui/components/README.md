# Components — per-component specs

Trace ID: TRC-UI-COMPONENT-SPEC-001

Each reusable Blazor component in `src/Web/FlowOS.Web/Components/**` gets a folder **mirroring its type name**, holding:

```
components/<ComponentName>/
  spec.md        ← the component spec (use _TEMPLATE.md)
  mockup.html    ← REQUIRED visual reference beside every spec — the approved washi illustration
                   of the component's variants & states (obeys component-canon; mirrors design
                   tokens with a provenance note, never invents its own palette)
```

Every spec **must** ship a `mockup.html` next to it — a spec without a mockup is incomplete.

Naming: `FlowButton/` for `FlowButton.razor`; PascalCase folder = type name, so it is machine-checkable against the source tree.

A component spec is **subordinate to canon**: it documents a component that composes only from [`../component-canon.md`](../component-canon.md) laws, obeys [`../page-canon.md`](../page-canon.md), and uses only [`../design-tokens.md`](../design-tokens.md) tokens. It never redefines them — it records the concrete component's **contract** (params, events, states, variants, a11y) and maps it to its canon section.

Relationship to page specs: [`../pages/`](../pages/) specs say *which* components a route composes; component specs here say *how each component behaves*. Feed/form/tab surfaces that page specs used to duplicate (Variant B IA re-scope) are documented once here.

Start a new component from [`_TEMPLATE.md`](_TEMPLATE.md). Grouped tracking: board tasks #1882–1889 under epic #1612 (#1881 umbrella).
