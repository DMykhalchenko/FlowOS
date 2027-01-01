# Studio public shop (`/s/{Slug}/shop`) — page spec

Boards: `SpaceShop`; the order `SpaceShopItem`, `SpaceShopItemCode`, `SpaceShopItemDone`, `SpaceShopItemSignedIn`, `SpaceShopItemDoneSignedIn`, `SpaceShopItemLeft`; from 768 px `DeskSpaceShopItem` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Route** | `/s/{Slug}/shop` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/StudioShopPage.razor` (the site) and `src/App/FlowOS.App/Components/Pages/ShopPage.razor` (the app, #14019); the shelf of both is `ShopShelf` and the order `ShopOrderSheet` in `src/Web/FlowOS.Web.UI/Components/Pages/Public/` |
| **Layout** | LandingLayout |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile (public discovery surface) — NOT the authenticated feed (`/me/feed`); no admin chrome, no `FlowDock`, no Radzen |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | **new canon — S1, spec-first for #4765.** No prior spec existed: `docs/ui/blueprints/public-storefront-discovery-ux.md` composes booking/class/service discovery only and explicitly does not cover physical shop products (Shop module `Order`/`Product`). This page is the sibling of `../classes/spec.md`, scoped down for its first shippable slice — browsing first, ordering for pick-up since #13749 (see *Scope* below). |

## Purpose

A studio's public, browsable product catalogue — the tenant-scoped counterpart to `/s/{Slug}/classes`, discovered live in the team chat (`#4765`): "У шопа нет публичного представления" — the Shop module (`src/Modules/Shop`) has full admin CRUD (`/admin/shop/products`) but no page where a studio's own students/clients can see what is for sale.

## Scope (explicit, per issue AC 3 — "not left implicit")

- **In scope (this slice):** browse a tenant's *published* products (name, category, price, image, in-stock/out-of-stock) as an anonymous or authenticated visitor.
- **Ordering for pick-up (#13749, D36-M2, DEC-313 items 2–3, DEC-445):** one product at a time, picked up and paid at the reception; see *The order*.
- **Out of scope:** a cart, paying on this page and «під замовлення» (the domain has no pre-order).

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

The states of the order are in *The order*.

## Behaviour

1. Resolve studio by `Slug` via `IPublicShopClient.GetPublicProductsAsync`; `null` name → not-found branch.
2. Render the published product grid as the board `SpaceShop` draws it (390 px): «‹ {Studio}» back link to `/s/{Slug}`, title «Магазин», lede «Замовте тут — заберете на рецепції.», a two-column grid of tiles — image (or a gradient tile with an image glyph when `ImageRef` is null — never a broken `<img>`), name, price, stock line. The category is not drawn. From 48rem (board `DeskSpaceShopItem`) the photo of the space stands on the left, 46 % of the page (40 % while the order panel is open), and the grid is `auto-fill` columns; the site strip is not drawn there.
3. A card of a product in stock is a link to `?product={id}`, which opens the order sheet; «Назад» closes it. A sold-out card is not pressable.

## The order

`ShopOrderSheet.razor` over `IPublicShopOrderClient`. A `FlowSheet` on a phone, a glass panel at the right edge from 1024 px, where the page narrows beside it. It is drawn only once the circuit is up, so a form pressed earlier cannot put a phone in the address bar.

| Step | Guest | Signed in |
|---|---|---|
| The product | quantity (1 … stock), «Забрати» with the address, «Оплата», «Імʼя», «Телефон», consent | the same without the fields; «Отримувач» shows the name and the masked phone the space will see |
| «Код із SMS» | six cells over one field, the resend timer, «Змінити номер»; there is no way round the code | — |
| «Замовлення прийнято» | product, total, where, «Тримаємо для вас до …» (`Order.PaymentWindow`, 3 days), payment | plus «Мої оплати» → `/me/payments` |

Rules:

- The name, the product, its price and its stock are checked before a code is sent, and again before it is spent. One proof places one order; a second press is ignored while the first is on its way.
- A code already sent stays good when the quantity has to be corrected.
- Signed in, a press with no answer may have placed the order (#14039): the quantity keys stay off until the server answers, and the next press asks for that same order. If the order was cancelled meanwhile, it is not told as accepted: the sheet says «Не вдалося замовити. Спробуйте ще раз.», and the press after it is a new order.
- Whose number it is, is read only after the code (DEC-365). A number that keys an account orders as that account; a number another sign-in holds is not told and orders as an unlinked client of the space.
- The client of a signed-in person gets the source «магазин» (`ClientOrigin.Shop`).

| Refusal | Where | Text |
|---|---|---|
| less is left | the product step | «Залишилось лише N шт. Зменште кількість.» |
| sold out / hidden or of another space | the product step, the key off | «Товар щойно закінчився.» / «Цього товару вже немає в магазині.» |
| the price changed | the product step, the new price shown | «Ціна змінилась: тепер N ₴. Перевірте й замовте ще раз.» |
| a wrong, used, expired or missing code; too many attempts | under the code; the key is off after the last attempt | the texts of the guest booking |
| the code could not be sent | above the consent | «Не вдалося надіслати код. Спробуйте ще раз або купіть на рецепції.» |

A verified phone may place several orders, each with its own code, and each holds its stock for 3 days; there is no limit per person.

## Test plan (Component; no `RequiresContainer`)

- Renders a tenant's published products from a fake `IPublicShopClient` (name, category, price, in-stock badge).
- Out-of-stock product renders the muted badge; in-stock renders none.
- Not-found, empty-with-action, and loading-skeleton states.
- `ShopOrderSheetTests`: the order through the real page, guest and signed in, and every refusal. `PublicShopOrderClientTests` (`RequiresContainer`): whose client, the code, stock, tenant isolation, DEC-365.
- Integration test (Shop Application layer): `GetPublicProductsQueryHandler` returns only `IsAvailable == true` products for the given tenant, and never another tenant's products (tenant isolation, per issue AC).

## Discrepancies / backlog

- No per-product detail route in this slice; if a future slice adds richer product info (description, multiple images), it gets its own route rather than overloading this card.
- The page of the space leads here when the shelf has something (#14026: the round key «Магазин» and the desktop tab). `/s/{Slug}/classes` and the catalogue have no link to the shop: no board draws one.
