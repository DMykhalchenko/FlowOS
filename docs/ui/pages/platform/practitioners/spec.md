# Practitioners — directory (`/platform/practitioners`) — page spec

| field | value |
|---|---|
| **Route** | `/platform/practitioners` (optional `?q=` — the search term, so a result can be linked to and reloaded) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/PractitionersPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — never `Host`. Not a route attribute; same mechanism as [`../users/spec.md`](../users/spec.md) → *Required states*. DEC-138 lowers the floor for **reading** the practitioner directory to Support; that role is granted to no one until the level policies are wired into the pages, so this page ships on `platform.admin` and moves with the policy, not with a rewrite |
| **Archetype** | Tenant-Desktop — a directory of flat divided rows. **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (page-canon §8a; siblings: [`../studios/spec.md`](../studios/spec.md), [`../users/spec.md`](../users/spec.md)) |
| **Status** | spec-done — **read-only** slice (#5980, parent #5966). The hide / unhide action is **not here**: DEC-139 §5 retires `PractitionerProfile.Suspend()` from the operator flow, and the mechanism that replaces it (`CatalogueHide` over `SubjectHidingChanged`) is a separate piece of work. |

## Purpose

An operator has no way to answer «які практики є на платформі і в якому вони стані?» without SQL. The only
moderation surface today is `POST /admin/practitioners/by-slug/{slug}/suspend`, and it needs a slug the
operator already has — the wrongly-public profile of #4859 was found through the public surface and a raw
database read. Two questions:

1. **Which practitioners exist, and in what state?** — the directory, every status.
2. **Which one is this?** — search by name or public address.

## Why this is not a feed cell

The same reason as [`/platform/users`](../users/spec.md): the ring is built from facets and `PlatformAdmin`
is authorization, not a facet (DEC-075). A Host must never see this surface.

## What is NOT here — and why it is a decision, not an omission

- **No action.** No suspend, no unsuspend, no hide, no delete. DEC-139 §5: operator hiding goes **only**
  through the hiding layer (`CatalogueHide`), because `Suspend()` overwrites `Status` — a prior Draft/Active
  cannot be restored — and `PractitionerProfileSuspended` has no consumer. Building a button on the retired
  mechanism would have to be torn out. The row therefore carries **no key and no dock**; when the hiding
  layer exists its action joins the row, and the hidden state joins the status pill.
- **No practitioner-private data.** No bookings, no prices, no clients, no messages, no contact data. A row is
  a public identity (name, address) plus a status.
- **No detail route.** Nothing on a practitioner's page is needed by an operator that the public profile does
  not already show; the row links to the **public** profile `/p/{slug}` (a suspended, draft or deleted profile
  answers as the public sees it — which is the fact an operator wants to confirm).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · one **line-field**
(§4a) · flat divided rows · status **pill** (dot + text). No **Plate**, no card-fills, no filter pills, no
Inspector, no table. Status is not a filter: the directory is **grouped** by status.

- **Header** — «Практики» + a muted line that states the state first («1 призупинений · 38 активних · 4
  чернетки» / «практиків немає»). Back link to `/platform` (`PlatformBackLink`).
- **Search line-field** — «Імʼя або адреса практика». Submitted with Enter or the trailing key, **never per
  keystroke** (every search is audited).
- **Groups** — «Призупинені», «Активні», «Чернетки», «Видалені», in that order, each a heading over rows. An
  empty group is **omitted**: the header line carries the counts. Suspended first because it means somebody
  decided something and may be waiting.
- **Practitioner row** — the whole row is one link to `/p/{slug}`:

```
[ Олена Коваль                                                          ]
[ /p/olena-koval                                                        ]
[ ● Призупинений                                                        ]
```

  Display name; the public address; the status pill in words. A **platform's own account** (service /
  internal account, `IInternalActorDirectory`) carries the word «службовий» after the address — the public
  directory excludes those, the operator directory must not, or the very profile #4859 had to hide would be
  invisible here. A row never shows an email, a phone or a raw GUID.
- **Bounded** — at most 50 rows, then «Показати ще». Says «показано N з M» whenever it is not the whole set.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8 — and:

- **no practitioners** — «Практиків ще немає». A fresh installation; not an error.
- **no match** — «Практиків за цим запитом не знайдено», saying what was searched (name or address).
- **permission-denied** — a signed-in Host: says the platform, not the studio, owns this surface; links back to
  `/me/feed`. Evaluated in-page through `IPlatformAdminGate`, and it gates **every data call**.
- **read failed** — «Не вдалося отримати» with a retry; **never** «практиків немає».
- **audit failed** — the audit write for a search failed: **no data is shown**, «Не вдалося записати в журнал
  — дані не показано» with a retry (ADR-0022 fail-closed).

## Behaviour

- **Data** — `ListPractitionersForOperatorQuery(term, skip)`, a Practitioner-module query under
  `Application/PlatformAdmin/`, taking a mandatory `OperatorContext`. A practitioner is platform-owned
  (DEC-011), so there is no tenant predicate to bypass; the seam is kept for the operator context and the
  audit, not for a filter.
- **Audit** — a search **with a term** writes one `platform.practitioners.search` entry, the term **stored
  masked**, **before** rows are returned; a failed write returns no data. A list with no term carries only a
  public name and address and is **not** audited (ADR-0022 §2), matching the studio directory. The audit is
  written by the Web-layer client, because the Practitioner module cannot reference Platform's trail.
- **Client** — `IPractitionersAdminClient`, resolving its handlers **per call** from a fresh
  `IServiceScopeFactory` child scope (ADR-0014).
- **Term** — matched as a case-insensitive fragment of display name or public address.
- **Order** — status group, then display name.
- **Responsive** — one column at every width; a row's second line wraps rather than truncating. Every control
  ≥44px hit area, 16px body text.

## Decisions and open items

**Decided elsewhere and applied here:** the read-audit rule and its granularity (ADR-0022); the role floor for
reading (DEC-138); no operator use of `Suspend()` (DEC-139 §5).

**Open — the hide action.** #5980 asked for suspend and unsuspend with an actor. DEC-139 supersedes that
mechanism. The action is a follow-up on the hiding layer; the existing `/admin/practitioners/*/suspend`
endpoints are left as they are and are not touched by this slice.
