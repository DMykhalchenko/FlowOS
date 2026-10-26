# Bring FlowOS to your city (`/bring-flowos`) — page spec

> **D36 (DEC-312, owner 2026-10-13):** this page becomes an owner's request («Ваш простір у FlowOS»): the role, the space, the city, a phone or Telegram; «NOT a request access form» below is superseded.

| field | value |
|---|---|
| **Route** | `/bring-flowos` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/ConversionFormPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Public-Marketing (form) — see [`../ARCHETYPES.md`](../ARCHETYPES.md) |
| **Mockup** | the old `mockup.html` (removed, #8174 — see `board-index.md`) — the component's, deliberately not a second one |
| **Эталон** | TRC-GROWTH-001 · TRC-SEO-001 |
| **Status** | washi-done (#2635); this spec added by #3602 |

> **The law for this surface lives in [`../../components/ConversionForm/spec.md`](../../components/ConversionForm/spec.md)** — what the form is *for* (the locale-density play, and the anti-goal of a «request access» form), its fields, validation, submission and the platform-scoped record it writes. This page spec exists so the **route** resolves (`flowos canon /bring-flowos`) and to state what is true of the page rather than of the form. It does not restate the component, and where the two ever disagree the component spec wins.

## Purpose

The route that serves the `ConversionForm`. One form, one page, no other content — a visitor arrives here from the landing's «Нас немає у вашому місті?» link, or from a shared link, to say *"there is no density in my city yet."*

## Component inventory

- `ConversionForm` — the whole page body (see its spec).
- `FlowIcon` — the submit key's check glyph.
- The banner, the skip link and the `#lp-main` landmark come from **`LandingLayout`**, not from this page (page-canon §8, #3612). This page renders **no** brand mark of its own: it did until #3602, which put two wordmarks on the route once the layout grew a banner.

## Required states

Only three of the canon set apply, because the page holds no data to load:

| state | how it renders |
|---|---|
| `ready` | the form (`.cf-shell` → `.cf-head` + fields + `.cf-dock` submit key) |
| `error` | server-side validation returns via the `error` query parameter and re-renders the form with the submitted values preserved (`name`/`email`/`city`/`discipline` query parameters) |
| *(page-specific)* `done` | `?done=…` → `.cf-done` confirmation panel with a link back to `/`, carrying the `generate_lead` analytics marker |

No `loading` (nothing is fetched), no `empty` (nothing is listed), no `permission-denied` (anonymous by design).

## Behaviour

- **Progressive enhancement, deliberately.** The form is a native `POST` with a `returnUrl` round-trip; `js/conversion-form.js` only swaps the submit key's label while in flight. It works with no circuit and before hydration — which matters on the one surface a stranger meets us on.
- **The action dock is the page's own** (`.cf-dock`, fixed, bottom-centred) rather than the canon nav-dock: this is a Public-Marketing form, outside the authenticated shell, so there is no nav-dock to contend with. It sits at the bottom, in thumb reach, as `component-canon.md` §4a requires of a form's confirm key.
- **Responsive:** one column at every width (`.cf-shell` is `max-width: 560px`, centred) — a form, per the ergonomics rule that forms stay ≤640px and never stretch.

## The application (DEC-312) — data and endpoint, layer 1/3 of #7575; the form, layer 2/3

Owner's answers 2026-10-26 (chat): the form asks for **no person's name** — `ConversionLead.Name` becomes **`SpaceName`**, the board's
«Назва простору» (column `name` → `space_name`; a row captured before holds a person's name there, with no role and no contact);
**one contact field** — a phone or a Telegram handle; the **e-mail is optional** (old rows keep it); the **discipline is not asked**
(the column stays for old rows); the **consent is the act of pressing «Надіслати»**, its line and the term to be drawn on the board
(DEC-323: kept while the application is open, anonymised when it is closed).

- `ConversionLead.CaptureRequest(role, spaceName, contact, city, attribution, now)` — `ConversionLeadRole` Owner · Teacher · Student (stored as its
  name), `LeadContact` (a phone normalised by `PhoneNumber`, or a handle with its `@`, lower-cased; **only the characters a phone is written with**
  — `PhoneNumber.TryCreate` alone would accept «+380 99 000 11 22 not-a-number»). Dedupe `(Contact, City)`: the handler's lookup plus the partial unique index
  `uq_conversion_leads_contact_city` on `(contact, lower(city))`.
- `POST /public/conversion` serves both shapes until the page moves to the board (layer 2/3): a form that posts a **`Role`** is the board's —
  `Role`, `SpaceName`, `Contact`, `City`; a bad field comes back as `?error=role,space,contact,city` with the role, the space and the city preserved and **never
  the contact** (a phone in a query string lands in logs and history). Without a `Role` the earlier fields (`Name`, `Email`, `City`, `Discipline`) apply.
- The contact is **not** copied into `ConversionLeadCaptured` or the administrators' alert (the outbox and the notification row cannot be anonymised);
  the event carries the role. The alert's «Email» line reads «—» for a lead without one.
- **The form (layer 2/3, #7575)** is drawn by the boards `BringFlowOS` · `BringFlowOSError` · `BringFlowOSDone` behind the default-off release flag `Release.Conversion.OwnerRequest` (on at staging; the owner turns it on in production once layer 3/3 lets the list show the new fields). With the flag off the page is the earlier form. The state table above holds for both: `ready`, `error` (`?error=role,space,city,contact` with `role` · `space` · `city` put back) and `done`. The fields, the consent line and the term are in [`../../components/ConversionForm/spec.md`](../../components/ConversionForm/spec.md).
- Not here: the list in `/platform/conversion-leads` with role, space and the masked contact (layer 3/3), the audited
  «Показати контакт» and the anonymising of closed leads (#7588).

## Discrepancies / backlog

- **`/terms` has the same lookup gap and a different cause** — its canon exists and *declares* the route ([`../privacy/spec.md`](../privacy/spec.md) covers `/privacy · /terms`, one component, two `@page` directives), but `flowos canon` resolves by **folder name**, so a spec that legitimately serves two routes is unreachable by its second one. That is a resolver gap, not missing canon, and adding a `pages/terms/` folder would create the duplicate canon #3602 was told to avoid. Filed as **flowos-ops#1033**, with the parser to copy (`PageSpecRouteGuardTests` already reads that metadata cell positionally).

- **SEO:** `<PageTitle>` + `<PublicPageMeta>` (description, canonical without query, `og:*` and the default share card; #8554); copy from `PublicResource`.
