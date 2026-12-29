# Contacts (`/contacts`) — page spec

> **D38 (DEC-327, owner 2026-10-13):** the space first, then support, mail and feedback; one source `PricingCatalogueOptions.Merchant` plus new fields.

| field | value |
|---|---|
| **Route** | `/contacts` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/ContactsPage.razor` |
| **Layout** | `DocumentLayout` (#8389) — «‹ Назад» + wordmark, no site strip (board `Contacts`); was `LandingLayout` (#3612) |
| **Auth** | anon (`@attribute [AllowAnonymous]` — `Components/Pages/_Imports.razor` authorizes by default) |
| **Archetype** | Public-Marketing ([`../ARCHETYPES.md`](../ARCHETYPES.md)) |
| **Board** | `canvas/Contacts.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-OPEN-CORE-BOUNDARY-001 → [`../../../architecture/domain/open-core-boundary-blueprint.md`](../../../architecture/domain/open-core-boundary-blueprint.md) §2 (context only — this page carries no pricing) |
| **Status** | shipped (#4161) |

## Purpose

A Ukrainian acquiring review expects a dedicated, linked-from-the-footer contacts page carrying the
legal entity, registration number, registered address, email, phone and support hours — the seller
half of `/pricing`'s acquirer-review contract (`../pricing/spec.md` §Acquirer-review contract), given
its own reachable address rather than living only inside another page's disclosure block. `/pricing`
already renders this same data from `PricingCatalogueOptions.Merchant` and omits every row it has no
value for; this page **extracts and expands** that block — same source, same omission rule, its own
route — so a reviewer (or anyone else) can find "who do I contact" without reading a pricing page
first.

The values are configuration, not code: they are owner-supplied (`Pricing:Merchant` — the same
section `/pricing` already binds, not a new one) and change without a deploy being the right
mechanism.

## Where the data comes from

**Reuses `PricingCatalogueOptions.Merchant`** (extended in #7595 with `SupportBot` and `FeedbackUrl`) (`src/Web/FlowOS.Web/Pricing/PricingCatalogueOptions.cs`,
already registered in `Program.cs` with `ValidateOnStart`) rather than introducing a second
configuration shape for the same six facts. This page does not read `Plans` — it has no prices to
show — only `Merchant`. Two pages binding one options type is deliberate: the requisites are one
fact, not two, and a second binding would let them drift.

## Component inventory

Public-Marketing archetype — no admin chrome, no nav-dock (`page-canon.md` §1). Composes:

- **Header** — h1 + one-line lead (a reachable human, not a form).
- **Rows (board `Contacts`, #7595)** — one ruled list, in this order, each a label, a value, an optional note and,
  when the row leads somewhere, its action on the right: **Підтримка** (the Telegram bot — `Merchant.SupportBot`, else the platform bot's `Telegram:PlatformBot:BotUsername` (#9308: one bot, named once),
  action «Написати» → `https://t.me/<bot>`), **Пошта** (`Merchant.Email`, «Написати» → `mailto:`), **Відгук про FlowOS**
  («Надіслати» → `Merchant.FeedbackUrl`, default `/feedback`; the one row that needs no configuration),
  **Оператор платформи** (`LegalName · РНОКПП RegistrationId` — the operator is a ФОП, as `/terms` and `/offer` say), **Адреса для листів** (`Address`). `Phone` and
  `SupportHours` are not on the board; they stay as plain value rows after the address because the acquirer review
  reads them here. Each row with no configured value is **omitted**, never rendered empty (same rule as `/pricing` —
  an empty row reads to a reviewer as a missing legal entity). The header carries the «FlowOS» eyebrow, the title and
  the lead that sends booking and payment questions to the space first.
- **Legal links** — `/terms`, `/privacy` (mirrors `/pricing`'s legal nav; no new link pattern).

Nothing bespoke: reuses the `.pr-row`/`.pr-key`/`.pr-val` definition-row primitives from
`PricingPage.razor.css` (scoped per Blazor CSS isolation — this page's own `.css` file repeats the
class names rather than sharing the file, since scoped CSS cannot cross component boundaries).

## Required states

| State | Handling |
|---|---|
| `ready` (fully configured) | All six rows render |
| `ready` (partial merchant data) | Rows with no value are **omitted**, never rendered empty |
| `ready` (no merchant data at all) | The page still renders — header + the feedback row + an honest one-line note that
contact details are not yet published, same shape as `/pricing`'s no-catalogue state; never a page
that looks broken or empty by accident |
| `loading` / `error` | Not applicable — `IOptions<PricingCatalogueOptions>` is resolved synchronously
at render (the same options object `/pricing` already binds with `ValidateOnStart`), so there is no
async region |
| `permission-denied` | Not applicable — anonymous |

## Behaviour

- **No primary action / no CTA.** This is a disclosure page, not a conversion surface — unlike every
  other Public-Marketing page in this repo, it owes no onward funnel edge (see Discovery-graph
  classification below).
- **Locale:** `FlowLanguageSwitcher` comes from `LandingLayout`'s banner; the page adds no second one
  (same rule as `/pricing`, AC #5 here).
- **Responsive:** mobile-first, single column at 390px; the row grid widens to a label+value pair from
  600px, identical breakpoint to `/pricing`'s disclosure block.
- **Theme:** inherits `<html data-theme>` like every public page; defines no theme carrier of its own.
- **SEO:** registered in `SEO/SitemapEndpoints.cs`; `<PageTitle>` + `<PublicPageMeta>` (description, canonical without query, `og:*` and the default share card; #8554) copy from
  `PublicResource`.
- **Footer:** linked from the landing footer (`Home.razor`) and from `/pricing`'s legal-link row.

## Scope boundaries (what this page is NOT)

- **Not a new configuration surface.** It reads `Pricing:Merchant`, the section `/pricing` already
  owns; it does not add a `Contacts` section.
- **Not a support form.** No message composer, no ticket queue — the acceptance criteria are explicit
  that this is the requisites, reachable, not a contact-us form.
- **Not the public offer or the refund policy** — those live at `/offer` and `/refund-policy` (#4160),
  linked from here the same way `/pricing` links them.

## Discrepancies / backlog

- **Owner-supplied requisites** — until `Pricing:Merchant` is configured in the deployed environment
  the page ships its honest empty-state note. Same open item `/pricing`'s spec already tracks
  (`open-core-boundary-blueprint.md` §7.2).
- **Shared public footer** — `Home.razor` owns the only full footer; this page's own footer/legal row
  duplicates the same three links as `/pricing`. Extraction is standing UI debt (`../pricing/spec.md`
  §Discrepancies), not this issue.
