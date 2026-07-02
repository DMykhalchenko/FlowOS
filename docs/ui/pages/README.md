# Pages — per-route specs

Each routable page gets a folder **mirroring its `@page` route**, holding:

```
pages/<route>/
  spec.md       ← the page spec (use _TEMPLATE.md)
  mockup.html   ← required — self-contained washi illustration (links the shared
                  tokens, not its own :root; light + dark; every required state
                  from §8's table that applies to this page)
  mockup.png    ← optional render
```

**`mockup.html` is mandatory — no page-spec ships without one.** A `spec.md` with no
paired mockup, or a paired mockup that's an empty/placeholder file, is not done;
treat it as a stub the same as an unfilled `_TEMPLATE.md` body (mirrors the same
rule in `../components/README.md`).

> Folder path = route segment, so it's machine-checkable against `../sitemap.md` (a Phase-4 guard asserts every `@page` route has a folder and vice-versa). Route-mirroring is deliberate: a semantic taxonomy drifts from code; a route mirror cannot.

Naming: `account/sign-in/` for `/account/sign-in`; bracket dynamic segments — `p/[slug]/` for `/p/{slug}`; `index/` for `/`.

A page spec is **subordinate to canon**: it composes components from [`../component-canon.md`](../component-canon.md), obeys [`../page-canon.md`](../page-canon.md), and uses only [`../design-tokens.md`](../design-tokens.md). It never redefines them.

Start a new page from [`_TEMPLATE.md`](_TEMPLATE.md). Archetype element-sets will live in `ARCHETYPES.md` *(Phase 3 — pending)*.
