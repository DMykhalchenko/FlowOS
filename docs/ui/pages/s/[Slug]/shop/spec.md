# Studio public shop (`/s/{Slug}/shop`) — page spec

Board: `canvas/SpaceShop.html`, `canvas/SpaceShopItem.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Route** | `/s/{Slug}/shop` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Public/StudioShopPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile (public discovery surface) — NOT the authenticated feed (`/me/feed`); no admin chrome, no `FlowDock`, no Radzen |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | **new canon — S1, spec-first for #4765.** No prior spec existed: `docs/ui/blueprints/public-storefront-discovery-ux.md` composes booking/class/service discovery only and explicitly does not cover physical shop products (Shop module `Order`/`Product`). This page is the sibling of `../classes/spec.md`, scoped down for its first shippable slice — read-only browsing, no checkout (see *Scope* below). |

## Purpose

A studio's public, browsable product catalogue — the tenant-scoped counterpart to `/s/{Slug}/classes`, discovered live in the team chat (`#4765`): "У шопа нет публичного представления" — the Shop module (`src/Modules/Shop`) has full admin CRUD (`/admin/shop/products`) but no page where a studio's own students/clients can see what is for sale.

## Scope (explicit, per issue AC 3 — "not left implicit")

- **In scope (this slice):** browse a tenant's *published* products (name, category, price, image, in-stock/out-of-stock) as an anonymous or authenticated visitor.
- **Out of scope (this slice):** purchasing/checkout, cart, and payment. `PlaceOrderCommand` already exists (Shop Application layer) but is exercised today only from the admin "place order on a client's behalf" flow (`/admin/shop/orders/new`) — no public checkout UX, payment-provider wiring, or anonymous-purchase abuse/rate-limit posture (`public-storefront-discovery-ux.md` → *Anti-Spam & Abuse Protection*) exists for it yet. Building that here would silently fold a second, unscoped feature (checkout) into a "browse" task. Follow-up: file a dedicated Feature once this slice ships and demand is confirmed.

## Domain grounding (verified against code 2026-09-03)

- **New** `GetPublicProductsQuery(TenantId)` / `GetPublicProductsQueryHandler` (`src/Modules/Shop/FlowOS.Modules.Shop.Application/Queries/GetPublicProductsQuery.cs`) — reuses `IProductRepository.GetAllByTenantAsync` (the same unpaged read `GetAllTenantProductsQueryHandler` uses for the admin catalogue, #2512) and filters to `IsAvailable == true` in the handler. **`IsAvailable` is the product's own publish flag** — `Product.Discontinue()` sets it `false` (`Product.cs:90`) — so this filter is "what the studio has taken down," not a new concept.
- **New** `IPublicShopClient.GetPublicProductsAsync(string tenantSlug, CancellationToken)` → `(string? StudioName, IReadOnlyList<ProductDto> Products)` (`src/Web/FlowOS.Web/Shop/PublicShopClient.cs`) — resolves the tenant by slug via `ITenantRepository.FindBySlugAsync` in a fresh DI child scope (ADR-0014), same pattern as `PublicScheduleClient`. `null` studio name = tenant not found.
- **Shop is a Pro capability (#3181)** — the admin form pages already ask `IProEntitlementQuery.IsProAsync` before rendering (defense-in-depth alongside the endpoint filter and the absent feed cell). This client asks the same question: a tenant found but not Pro returns `(StudioName, [])` — an empty shop, never a 404 (the studio itself is real) — so a tenant that downgraded from Pro after creating products cannot still show them to an anonymous visitor.
- `ProductDto(Guid Id, string Name, string Category, long PriceKopecks, int StockCount, bool IsAvailable, string? ImageRef)` — unchanged, reused from the admin read. `ImageRef` served at `/media/{ref}` exactly as the admin edit page already does.
- **Existence gate**: `PublicSurfaceExistenceMiddleware` — new `StudioShopRoute` regex `^/s/(?<slug>[^/]+)/shop/?$` joins the existing `StudioClassesRoute`/`StudioHomeRoute` chain, same `tenant is { Status: TenantStatus.Active }` check (`ResolveAsync`).

## States & derivation

One card per product, price via `PublicPriceDisplay.Format(kopecks)` (the same public money formatter `../classes/spec.md` → *Price* uses — invariant-formatted, hryvnia sign, trailing zeros dropped).

| State | Condition | Copy (key) | Tone |
|---|---|---|---|
| In stock | `StockCount > 5` | «в наявності» (`StudioShop.InStock`) | `--sumi-2`, 12px — the line under the price on the board |
| Low stock | `1 ≤ StockCount ≤ 5` | «N шт.» (`StudioShop.Left`) | same line; the board shows «2 шт.» — the threshold 5 is an agent choice, open question to the owner (#8386) |
| Out of stock | `StockCount == 0` | «Немає в наявності» (`StudioShop.OutOfStock`) | same line, image slightly dimmed. The board's third copy «під замовлення» has no domain behind it (no pre-order) and is NOT implemented |

A product with `IsAvailable == false` (discontinued/hidden) never reaches this page — filtered server-side (see *Domain grounding*), not hidden client-side, so it cannot leak through a slow client or a stale cache.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | A real skeleton matching the grid layout (header bar + N card placeholders), copying `../classes/spec.md`'s `cls-skel` pattern — no plain-text "Loading…". |
| empty data | Studio resolves, zero published products → a friendly empty message (`StudioShop.Empty`) plus one next action: link back to `/s/{Slug}` (mirrors `../classes/spec.md`'s empty-schedule → studio-front-door rule, #3720 — an empty shop is not a reason to leave the studio's site entirely). |
| not found | Slug doesn't resolve → dedicated not-found branch (reuses `StudioClasses.NotFound` / `StudioClasses.BackToHome` — the same text already shared across `StudioPublicHomePage`) + HTTP 404 answered by `PublicSurfaceExistenceMiddleware` before the request reaches Blazor (see `../spec.md` → *Required states* for the mechanism). |

No mutation states in this slice — the page is read-only (see *Scope*).

## Behaviour

1. Resolve studio by `Slug` via `IPublicShopClient.GetPublicProductsAsync`; `null` name → not-found branch.
2. Render the published product grid as the board `SpaceShop` draws it (390 px): «‹ {Studio}» back link to `/s/{Slug}`, title «Магазин», lede «Купити можна на рецепції.» until a product can be ordered here (owner, 2026-12-29, #13749; the board's «Замовте тут — заберете на рецепції.» comes back with the order), a two-column grid of tiles — image (or a gradient tile with an image glyph when `ImageRef` is null — never a broken `<img>`), name, price, stock line. The category is not drawn. No desktop board: from 48rem the grid becomes `auto-fill` columns (rule 1 of the board index).
3. No primary page-level action — this is a browse surface with no next step to fast-path (per *Scope*, there is nothing to buy yet); a card is not a link (no per-product detail page exists in this slice either — the list *is* the page).

## Test plan (Component; no `RequiresContainer`)

- Renders a tenant's published products from a fake `IPublicShopClient` (name, category, price, in-stock badge).
- Out-of-stock product renders the muted badge; in-stock renders none.
- Not-found, empty-with-action, and loading-skeleton states.
- Integration test (Shop Application layer): `GetPublicProductsQueryHandler` returns only `IsAvailable == true` products for the given tenant, and never another tenant's products (tenant isolation, per issue AC).

## Discrepancies / backlog

- Checkout/purchasing is explicitly deferred — see *Scope*. Tracked as a follow-up Feature once this slice ships.
- No per-product detail route in this slice; if a future slice adds richer product info (description, multiple images), it gets its own route rather than overloading this card.
- No link from `/s/{Slug}` or `/s/{Slug}/classes` to this new route yet — the issue's AC covers reachability by direct URL only. Cross-linking is a small follow-up once this page exists to link to.
