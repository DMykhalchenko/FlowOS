# FlowOS Branding

Trace IDs: FLOWOS-UI-M0-FOUNDATION, FLOWOS-BRANDING-THEMING, FLOWOS-TENANT-BRANDING, TRC-BRANDING-001
Related: #163, #164, #327

## Product Brand Direction

**Working name:** FlowOS — use exactly this capitalisation in all code identifiers, documentation, and UI copy. Do not use "Flow OS", "flowos", or "Flowos".

**Brand positioning:** Professional, calm, and modern. FlowOS serves yoga studios, wellness centres, and fitness businesses. The visual language should feel purposeful and grounded — not generic SaaS, not overly playful.

**Tone:** Clear and direct. No filler copy. Localisation minimum: `uk-UA`.

**Visual identity principles:**

- Calm operational clarity before decoration.
- Rounded, organic softness is allowed, but component and logo geometry must stay precise.
- Brand visuals should suggest flow, balance, continuity, and trustworthy operations without literal yoga clichés.
- Avoid generic SaaS gradients, decorative blobs, overused lotus silhouettes, and stock wellness imagery as primary identity.
- Tenant identity should be visible in tenant-facing experiences; FlowOS identity should remain visible in platform-owned experiences.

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

## Logo System

FlowOS logo assets must support platform-owned surfaces and small-size product chrome.

Required logo variants:

| Asset | Purpose | Format |
|---|---|---|
| Primary horizontal logo | Website header, auth, platform admin, documents | SVG primary, PNG export |
| Compact logo | Sidebar, small headers, constrained layouts | SVG primary, PNG export |
| Symbol mark | Favicon, app icon base, loading mark, Telegram avatar base | SVG primary |
| Monochrome logo | Single-colour contexts, emboss/print fallback | SVG |
| Inverse logo | Dark backgrounds | SVG and PNG |

Logo rules:
- Use exact product name `FlowOS`.
- Keep clear space around logo equal to at least the symbol mark width.
- Do not stretch, rotate, outline, recolour outside approved token/asset variants, or place on low-contrast backgrounds.
- Do not combine FlowOS platform logo with tenant logo as a single lockup unless a dedicated co-branding rule is added later.
- Tenant-facing public website headers use tenant logo first; FlowOS logo may appear only in platform/legal/support contexts where appropriate.

Minimum sizes:
- Horizontal logo: 120 px wide on web.
- Compact logo: 80 px wide on web.
- Symbol mark: 24 px square minimum for UI chrome.
- Favicon exports must remain recognizable at 16 px.

## Symbol Mark Requirements

The symbol mark is the base for favicon, app icon, loading indicator, and Telegram avatar.

Rules:
- Must remain recognizable at 16 x 16 px.
- Must work in one colour.
- Must not rely on thin strokes below 1.5 px at 24 px size.
- Must have a square composition with safe area for rounded app-icon masks.
- Must avoid fine text, gradients as the only distinguishing feature, and overly detailed yoga/wellness motifs.

## Favicon Requirements

Required favicon exports:

```text
favicon.ico
favicon-16x16.png
favicon-32x32.png
apple-touch-icon.png 180x180
site.webmanifest icons 192x192 and 512x512
```

Rules:
- Use the symbol mark, not the full wordmark.
- Provide light/dark compatible variants if contrast fails in browser tab contexts.
- Tenant favicon may replace FlowOS favicon only on tenant public/client surfaces.
- Platform admin, auth, and billing surfaces use FlowOS favicon.

## Application Icon Requirements

Application icons are used for PWA/future app install surfaces and must be prepared even if native mobile remains out of MVP scope.

Required exports:

| Size | Purpose |
|---|---|
| 192 x 192 PNG | PWA manifest |
| 512 x 512 PNG | PWA manifest and stores/future packaging |
| Maskable 512 x 512 PNG | Android/PWA maskable icon |
| SVG source | Canonical editable source |

Rules:
- Use the symbol mark with sufficient safe area for circular and rounded masks.
- Do not include tiny wordmark text.
- Provide light and dark background variants only when required by platform context.
- Keep platform app icons FlowOS-branded; tenant-specific app icons require a future white-label decision.

## Telegram Avatar Requirements

Telegram avatars represent the enabled tenant bot or FlowOS platform bot depending on context.

Rules:
- Tenant bot avatar uses tenant logo or tenant symbol when available.
- FlowOS platform bot avatar uses the FlowOS symbol mark.
- Avatar must be readable in a circular crop at 40 px.
- Avoid text-heavy avatars.
- Use high-contrast background and safe padding.
- Do not expose internal environment names such as staging or tenant IDs in avatar artwork.

Recommended export:

```text
telegram-avatar.png 512x512
telegram-avatar.svg source
```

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

## Iconography Style

Functional iconography is governed by `docs/ui/design-policy.md`. Branding-specific iconography must follow these additional rules:

- Use the same visual weight as product UI icons.
- Prefer simple line icons for admin/client functionality.
- Public website feature icons may be more expressive, but still use the same geometry and stroke logic.
- Do not mix filled, outlined, 3D, and illustrative icon styles in one surface.
- Tenant brand assets must not replace functional icons such as search, save, warning, calendar, or payment.
- Icons must never be the only indicator for critical state.

## Loading Indicator Guidelines

Loading visuals should communicate continuity and calm progress without becoming decorative noise.

Rules:
- Use skeleton loading for data-heavy admin/client views.
- Use compact spinners or progress indicators only for short waits.
- Use the FlowOS symbol mark as a branded loading mark only on platform-owned boot/loading screens.
- Tenant-facing loading screens may use tenant logo when a tenant context is already known.
- Avoid looping animations longer than necessary.
- Respect `prefers-reduced-motion`.
- Never block the whole page when only a section is loading.

## Empty-State Visual Guidelines

Empty states should help the user take the next useful action.

Rules:
- Use small, quiet illustrations or icons; avoid large decorative artwork in admin workflows.
- Pair every operational empty state with action copy where a next action exists.
- Do not use humour or playful copy for payment, attendance, tenant suspension, security, or audit states.
- Public website empty media/gallery states should remain tenant-branded and visually polished.
- Client empty states should explain what will appear there after the first booking, membership, order, or reward.

Examples:
- Empty schedule: show `Create class session` for authorized staff.
- Empty bookings: show `Book a class` for clients.
- Empty payments: show neutral history copy, not an error state.

## Motion and Animation Guidelines

Motion must support orientation, feedback, and brand feel.

Rules:
- Public website motion may be more expressive, following landing-page motion principles in `docs/ui/design-policy.md`.
- Admin/client motion should be subtle and utilitarian: focus transitions, row expansion, route changes, toasts.
- Do not animate layout in a way that moves primary controls unexpectedly.
- Animate `opacity` and `transform`; avoid layout-triggering properties.
- No auto-playing decorative loops on operational surfaces.
- Use reduced-motion fallbacks for every branded animation.
- Loading and success animations must not delay completion of the underlying workflow.

Recommended durations:
- UI hover/focus transitions: 120-180 ms.
- Toast/inline message entrance: 160-240 ms.
- Public landing reveal: 400-600 ms.
- Branded boot/loading mark: only while real loading is in progress.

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

## Asset Export Requirements

Canonical source files:
- Keep editable vector sources for logo, symbol mark, favicon, app icon, and Telegram avatar.
- SVG is the canonical web vector format.
- PNG exports are generated from source assets and should not be manually edited.

Recommended repository layout once assets are added:

```text
assets/brand/
  flowos-logo.svg
  flowos-logo-inverse.svg
  flowos-logo-monochrome.svg
  flowos-symbol.svg
  favicon/
  app-icons/
  telegram/
```

Export rules:
- SVGs must not include embedded scripts, external references, or editor-specific metadata that increases payload unnecessarily.
- PNG exports must be optimized.
- Provide alt text guidance for non-decorative logo use.
- Maintain light/dark variants where contrast requires it.
- Do not commit source design files larger than necessary without an explicit storage decision.
- Tenant-uploaded assets must be validated for file type, size, dimensions, and safe rendering before use.

Accessibility checks:
- Logo and icon variants must meet contrast requirements in intended placements.
- Symbol mark must remain recognizable at small sizes.
- Motion assets must include reduced-motion alternatives.

---

## References

- `docs/ui/design-policy.md` — token definitions, typography, component rules
- `docs/product/information-architecture-and-navigation.md` — **current-truth** IA & navigation (TRC-IA-NAV-001); UX principles/landing motion in the superseded `ux-ia.md` (historical)
- `docs/product/personas-human-first.md` — user intent and workflow priorities (historical studio-centric model was at _archive/product/personas-and-workflow-journeys.md, deleted in #4348, recoverable via `git log`)
- `docs/patterns/blazor-patterns.md` — Blazor component and styling patterns
- `docs/architecture/tenant-strategy.md` — tenant isolation rules
