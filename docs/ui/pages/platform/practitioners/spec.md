# Practitioners — directory (`/platform/practitioners`) — page spec

> **D37 (DEC-317, owner 2026-10-13):** the states публічний · прихований власником · прихований платформою; a hide with a reason the teacher sees.

| field | value |
|---|---|
| **Route** | `/platform/practitioners` (optional `?q=` — the search term, so a result can be linked to and reloaded) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/PractitionersPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — never `Host`. Not a route attribute; same mechanism as [`../users/spec.md`](../users/spec.md) → *Required states*. DEC-138 lowers the floor for **reading** the practitioner directory to Support; that role is granted to no one until the level policies are wired into the pages, so this page ships on `platform.admin` and moves with the policy, not with a rewrite |
| **Archetype** | Tenant-Desktop — a directory of flat divided rows. **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md) |
| **Board** | `canvas/PlatformTeachers.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; siblings: [`../studios/spec.md`](../studios/spec.md), [`../users/spec.md`](../users/spec.md)) |
| **Status** | spec-done — the read-only directory (#5980, parent #5966) plus the **catalogue hide** action (#6043, DEC-139): a per-row key that hides a practitioner from the catalogue and takes it back — see *Catalogue hide*. `PractitionerProfile.Suspend()` stays retired from the operator flow (DEC-139 §5). |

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

- **No suspend, no unsuspend, no delete.** DEC-139 §5: operator hiding goes **only** through the hiding layer
  (`CatalogueHide`), because `Suspend()` overwrites `Status` — a prior Draft/Active cannot be restored — and
  `PractitionerProfileSuspended` has no consumer. The actions of a teacher are the catalogue hide
  (*Catalogue hide* below) and, since D49-D7a, the take-down of an **own** discipline (*Own-discipline take-down* below); there is **no dock**.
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
  (DEC-011 (only its InstructorAssignment part is DEC-031's)), so there is no tenant predicate to bypass; the seam is kept for the operator context and the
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

## Catalogue hide (#6043, DEC-139)

One per-row key, **«Сховати з каталогу»**, or **«Повернути в каталог»** on a row that is hidden. It is a
**sibling of the row link, never inside it** (a button inside an anchor is invalid and would make the whole row
a mis-tap target). It opens **one confirmation sheet** — a bottom sheet on a phone, a centred dialog ≤ 640px
from tablet up (the sheet of [`../users/spec.md`](../users/spec.md) → *Account controls*): the action's name ·
what will and will not happen · the ONE practitioner as the same name + address the row shows · **Reason**
(required, ≥10 characters — `AccountControlRules.MinReasonLength`) · Cancel · a primary that is **disabled
until the reason is long enough** and is never pre-focused or the Enter default of the field.

- **What it does.** Records the source `CatalogueHide` on the person's hiding row (a Platform aggregate keyed by
  the actor — it sits *over* the person's settings and `PractitionerProfile.Status` and modifies neither, so
  «Повернути» restores exactly what was there), writes **one** operator audit entry with the reason
  (`platform.practitioners.catalogue_hide` / `catalogue_clear`) in the same transaction, and raises
  `SubjectHidingChanged` (effective level + a per-actor version) through the outbox.
- **What it does not do.** The direct link `/p/{slug}` keeps working; booking and publishing continue
  (DEC-139 §4). It hides from **discover, search and the sitemap** only. An account lock (DEC-141) is a
  different source and is not touched here — clearing the catalogue hide leaves a lock in force.
- **Honesty — recorded is not in force.** Until the discover consumer of `SubjectHidingChanged` lands, the hide
  is **recorded but has no effect on any surface**. The page says so plainly: a hidden row carries the line
  «Записано — ще не діє: пошук платформи цього поки не читає», and the sheet says the same before the operator
  confirms. It never reads as if the person has already disappeared. That text is removed by the discover
  consumer's task, not by this one.
- **Hidden state.** A **second pill** in words — «Схований з каталогу» — beside the status pill, never
  replacing it: the status is the person's own; the hide is the operator's. The header line counts hidden
  practitioners when there are any («1 схований з каталогу · …»).
- **Errors, in words.** Reason too short (`hiding.reason_required`), already hidden / not hidden (someone else
  acted first — the row refreshes, the operator is told), and a generic «Не вдалося» that changes nothing.
  A failed change is never shown as done. The hidden set is read together with the page; a failed read of it is
  a failed read (**never** «не схований»).
- **Auth.** The same in-page gate as the rest of the page. DEC-138 puts the hide at **Operator** level; the
  page moves to the Operator policy with the other `/platform` pages when level policies are wired in, and the
  policy already admits Operator, Admin and Owner (`AuthorizationPolicies.PlatformOperator`).

## Decisions and open items

**Decided elsewhere and applied here:** the read-audit rule and its granularity (ADR-0022); the role floor for
reading (DEC-138); no operator use of `Suspend()` (DEC-139 §5).

**Superseded — suspend / unsuspend.** #5980 asked for them; DEC-139 replaced the mechanism, and the action
above is that replacement. The existing `/admin/practitioners/*/suspend` endpoints are left as they are and are
not touched.

**Open — the consumers.** Discover, feed and schedule each need a handler + local projection of
`SubjectHidingChanged` (DEC-139 §3, §6–§8); until discover has one, the hide is recorded and not in force.

## Own-discipline take-down (D49-D7a, owner 2026-11-05)

Boards: [`PlatformTeachersOwn`](../../../redesign/canvas/PlatformTeachersOwn.html) (the teacher's panel) · [`PlatformTeachersTakeDown`](../../../redesign/canvas/PlatformTeachersTakeDown.html) (the take-down).

A teacher adds their own discipline themselves and it is on `/p` at once (post-moderation). A platform administrator can take it down.

- **The panel.** Under «Простори» the teacher's panel gains **«Власні дисципліни»**: one row per own discipline — its name, the direction · when it was added · «на /p з позначкою «своя»» — and a **«Зняти»** key at the row's end (rose, like the hide). Absent when the teacher has none. System disciplines are not listed and cannot be taken down here.
- **The take-down.** «Зняти» opens the **same side panel** (desktop) with the kicker «Зняти власну дисципліну · D49-D7a»: the discipline · **«Що станеться»** (it leaves `/p`; the teacher gets a message with the reason) · **«Чого ні»** (the other disciplines, ★, years and certificates stay; the teacher cannot restore this one, only add another) · **«Причина»** (required, ≥10 characters, goes to the Audit). The primary «Зняти дисципліну» is disabled until the reason is long enough; «Скасувати» returns to the panel.
- **What it does.** `TakeDownOwnDisciplineAsync` → the aggregate removes the discipline and raises `OwnDisciplineTakenDown` with the reason; one operator audit entry with the reason is written in the same step. Permission: `PlatformAdmin`, as the hide.
- **Not here.** No «Поскаржитись» on `/p` (the general «Звʼязок» exists); no restore.

## «Написати викладачу» (#13552, DEC-425, D37-T1)

Board: [`PlatformTeachersWrite`](../../../redesign/canvas/PlatformTeachersWrite.html). The same sheet as «Написати власнику» of a space: who it goes to and from whom are read-only lines; **«Причина»** (required, goes to the Audit only) and **«Повідомлення»** (what the teacher reads). The message goes into the teacher's own thread «Підтримка FlowOS». The key stands beside the hide key of the teacher; while the page draws rows without the side panel of `PlatformTeachers`, it stands in the row.
