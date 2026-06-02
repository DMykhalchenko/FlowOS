# FlowOS Branding

Trace IDs: FLOWOS-UI-M0-FOUNDATION, FLOWOS-BRANDING-THEMING, FLOWOS-TENANT-BRANDING
Related: #163, #164

## Product Brand Direction

**Working name:** FlowOS — use exactly this capitalisation in all code identifiers, documentation, and UI copy. Do not use "Flow OS", "flowos", or "Flowos".

**Brand positioning:** Professional, calm, and modern. FlowOS serves yoga studios, wellness centres, and fitness businesses. The visual language should feel purposeful and grounded — not generic SaaS, not overly playful.

**Tone:** Clear and direct. No filler copy. Localisation minimum: `uk-UA`.

---

## Platform vs. Tenant Brand Layers

FlowOS has two distinct brand layers:

| Layer | Owned by | Purpose |
|---|---|---|
| **Platform brand** | FlowOS (the SaaS product) | Login/signup screens, billing portal, platform admin panel, error pages, emails from the platform |
| **Tenant brand** | Each studio/tenant | Public website, client area, booking flow, receipts, reminder notifications |

These layers must not bleed into each other. A client booking a class at "Zen Studio" must see Zen Studio's branding — not FlowOS branding.

---

## Tenant Branding Model

Each tenant may customise the following through the admin area:

| Field | Notes |
|---|---|
| Studio name | Displayed in page titles, emails, receipts |
| Logo (light variant) | Used on light backgrounds and white emails |
| Logo (dark variant) | Used on dark backgrounds and dark-themed UI |
| Primary colour | Used for CTA buttons, highlights, links in tenant-facing UI |
| Accent colour | Optional secondary highlight |
| Favicon | Per-tenant browser tab icon |
| Default locale | Used as fallback for all tenant-facing copy |

**Limits:** Tenants may not override typography families, component shape/layout, or accessibility contrast requirements. Tenant primary colour must pass WCAG AA contrast checks against white and near-black backgrounds.

---

## White-Label Boundaries

FlowOS is not a white-label platform in the full sense. The following are **not** customisable by tenants at MVP:

- Component structure and layout system
- Typography family (one shared system-level font stack)
- Animation timing and motion model
- Admin area design (tenants see FlowOS-branded admin)
- Platform-level pages (login, billing, support)

If white-label demand increases post-MVP, a dedicated sub-domain theming system can be introduced, scoped by `TenantId` at runtime. This decision requires a new ADR.

---

## Light / Dark Theme Model

All UI surfaces — public website, client area, admin area — must support both light and dark themes.

**Implementation approach:**

- Use CSS custom properties (design tokens) as the single theming layer.
- A root `data-theme="light"` / `data-theme="dark"` attribute controls the active token set.
- Components never use hardcoded colour values — always a token variable.
- User preference: respect `prefers-color-scheme` media query as the default; allow manual toggle per user.
- Tenant primary colour is injected as a CSS custom property at the tenant layout root.

**Token categories:**

| Category | Examples |
|---|---|
| `--color-surface-*` | Page backgrounds, cards, sidebars |
| `--color-text-*` | Primary, secondary, disabled, inverse text |
| `--color-border-*` | Default, focus, error borders |
| `--color-action-*` | CTA background, hover, active, disabled |
| `--color-tenant-primary` | Injected per tenant |
| `--color-tenant-accent` | Injected per tenant (optional) |
| `--color-feedback-*` | Success, warning, error, info states |

---

## Public Booking / Client Portal Customisation Model

The client-facing portal (booking flow, client area) renders with the active tenant's branding:

1. Tenant logo replaces FlowOS logo in the header.
2. Tenant primary colour drives CTA button colours and link colours.
3. Studio name appears in browser title, email subjects, and notification copy.
4. All customisation is applied at render time via CSS tokens and layout context — not by generating separate code per tenant.

Tenant branding configuration is read via `ITenantBrandingProvider` (Application interface). Infrastructure resolves it from tenant settings. Components never read brand config directly.

---

## Trade-Offs

| Decision | Trade-off |
|---|---|
| CSS custom properties for theming | Simple, broadly supported, zero JS required. Limitation: no per-component theme isolation without shadow DOM. |
| One font stack for all tenants | Simpler maintenance and performance. Reduces brand differentiation for tenants who want custom fonts. |
| Tenant primary colour only (not full palette) | Avoids accessibility risks from arbitrary tenant colour choices. Limits expressive branding range. |
| Admin area is FlowOS-branded | Simpler, consistent UX for admins. Not suitable if tenants need to demo the admin to their own customers. |

---

## References

- `docs/ui/design-system.md` — token definitions, typography, component rules
- `docs/product/ux-ia.md` — page inventory, UX principles, landing motion model
- `docs/patterns/blazor-patterns.md` — Blazor component and styling patterns
- `docs/architecture/tenant-strategy.md` — tenant isolation rules
