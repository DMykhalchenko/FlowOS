# Pages — per-route specs

Each routable page gets a folder **mirroring its `@page` route**, holding:

```
pages/<route>/
  spec.md       ← the page spec (use _TEMPLATE.md)
  mockup.html   ← the approved illustration (links the shared tokens, not its own :root)
  mockup.png    ← optional render
```

> Folder path = route segment, so it's machine-checkable against `../sitemap.md` (a Phase-4 guard asserts every `@page` route has a folder and vice-versa). Route-mirroring is deliberate: a semantic taxonomy drifts from code; a route mirror cannot.

Naming: `account/sign-in/` for `/account/sign-in`; bracket dynamic segments — `p/[slug]/` for `/p/{slug}`; `index/` for `/`.

A page spec is **subordinate to canon**: it composes components from [`../component-canon.md`](../component-canon.md), obeys [`../page-canon.md`](../page-canon.md), and uses only [`../design-tokens.md`](../design-tokens.md). It never redefines them.

Start a new page from [`_TEMPLATE.md`](_TEMPLATE.md). Archetype element-sets will live in `ARCHETYPES.md` *(Phase 3 — pending)*.
