# Platform roles — who may act on the platform (`/platform/roles`) — page spec

> **D37 (DEC-319, owner 2026-10-13):** the grades of DEC-138 stay; «Юрист» is a right over any grade; no self-grant.

| field | value |
|---|---|
| **Route** | `/platform/roles` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Roles/PlatformRolesPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — Admin and Owner only (DEC-138 §3: role management is an **Admin** action). Not a route attribute; see *Required states*. The **client re-checks the caller's role against the store on every call** — a revoked operator's open circuit still carries the role it connected with |
| **Archetype** | Tenant-Desktop — a report of flat divided rows with an action per row. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md) |
| **Board** | `canvas/PlatformRoles.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; siblings: [`../users/spec.md`](../users/spec.md), [`../audit/spec.md`](../audit/spec.md)) |
| **Status** | spec-done — #5977 (parent #5964), DEC-138 |

## Purpose

Until this page the only way to hold a platform role was `Platform:Admins` in configuration: a seeder that
**grants and never revokes**, keyed by email, so a phone-keyed account could not be granted anything and no
role could ever be taken away without editing a config file and a database. DEC-138 made the roles graded
(Owner ⊇ Admin ⊇ Operator ⊇ Support); this page is where they are granted and revoked, with a reason, on the
audit trail.

## Why this is not a feed cell

Same reason as [`/platform/users`](../users/spec.md): the Стрічка ring is built from **facets**, and platform
roles are authorization, not a facet (#2583, DEC-075).

## What is NOT here — and why it is a decision, not an omission

- **No "change role".** A person holds exactly one role (DEC-138 §1). Moving someone from Operator to Admin is
  a revoke and a grant, each with its own reason and its own audit entry — the trail has a key per verb, not a
  third one for "changed".
- **No role for oneself.** Every caller already holds a role (Admin or Owner), so a grant to oneself is refused as «Уже має роль» — there is no shortcut to raise one's own level.
- **No BillingAdmin.** It stays unused (DEC-138 §2) and is neither listed nor grantable.
- **No editing the seeder's config from here.** `Platform:Admins` still grants Admin at boot (DEC-138 §5). This
  page revokes that grant like any other.

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · **line-field**
(§4a) for the account search · flat divided rows · **dot + text** for nothing but state · a confirmation
**sheet** (bottom sheet on a phone) for the one irreversible-feeling act. No **Plate**, no card-fills, no filter
pills, no table, no action dock.

- **Header** — «Ролі платформи» + a muted line that states the page's state first («Утримувачів: 4 · ваша роль:
  Адміністратор»).
- **Holders** — «Хто має роль», rows ordered by role (highest first), then by name. One row **per role held**,
  so a person still holding two roles from before the model was graded shows both and can lose each.
- **Grant** — «Надати роль»: one §4a line-field (phone, email or account key), submitted with Enter or the
  trailing key, **never per keystroke** (every lookup is audited), then up to five account rows.
- **Confirmation sheet** — one sheet for both verbs.

### Holder row

```
[ olena@example.com                     Оператор ]
[ Це ви                          [ Зняти роль ] ]
```

- The person: email in full, else the phone **masked to its last four digits** (the floor of
  `/platform/users`), else a short id. «Це ви» marks the caller's own row.
- The role **in words**: «Підтримка» · «Оператор» · «Адміністратор» · «Власник».
- **«Зняти роль»** appears only where the caller may act (DEC-138 §4): an Admin sees it on Support and
  Operator rows; an Owner on every row. A row the caller may **not** act on carries no key and, on Admin and
  Owner rows seen by an Admin, the line «Лише Власник знімає цю роль».
- **The last Owner** shows the key **disabled with its reason**: «Це єдиний Власник — спершу надайте роль
  іншому». Never hidden: a missing key reads as "not allowed", and here the truth is "not yet".

### Grant flow

1. The operator enters a phone, email or account key and presses **«Знайти»** (or Enter).
2. Each account row states what an operator needs to be sure it is the right person — key shape, email,
   masked phone, whether the number is confirmed (the same facts as `/platform/users`) — plus a role picker (`OptionPicker`, D47-L1 — segments for two roles, no native `<select>`, #7662)
   limited to what the **caller may grant** (Admin: Підтримка, Оператор; Owner: all four) and a **«Надати»**
   key.
3. An account that **already holds a platform role** shows that role instead of the picker: «Уже має роль:
   Оператор». To change it, revoke first.
4. «Надати» opens the confirmation sheet.

### Confirmation sheet

Names **who** and **which role**, says what happens in one sentence («Оператор зможе блокувати акаунти та
призупиняти студії. Роль діятиме з наступного запиту.» / «Роль буде знято з наступного запиту; відкриті сесії
втратять доступ до платформи.»), and asks for a **required reason** (a textarea; the confirming key stays
disabled while it is empty). Keys: «Підтвердити» · «Скасувати». One tap does nothing irreversible-looking without
the reason. On success the sheet closes and the holders list is re-read — the page shows the store, not a local
guess.

## Required states

| state | what it shows |
|---|---|
| Loading | skeleton rows; no data call is made before the in-page gate passes |
| Denied | not an error the user can fix — the platform, not the studio, owns this surface; a link back |
| Ready | header + holders + grant |
| Read failed | an error with «Спробувати ще», **never** «ролей немає» |
| Audit refused | its own message («Не вдалося записати в журнал — нічого не показано»); fail closed |
| Grant found nothing | «Жодного акаунта за цим запитом» — asserted only when the lookup succeeded |
| Change refused | the specific reason in words (already holds a role · last Owner · not permitted · reason missing), inline in the sheet, the sheet stays open |
| Change failed | «Не вдалося зберегти зміну», nothing changed; the list is re-read so it cannot lie |

## Audit

- **Every change writes one operator audit entry** with the acting operator, `platform.roles.grant` /
  `platform.roles.revoke`, the target account, and the reason — prefixed with the role («Operator: …») because
  the entry has no field for the role itself. The entry is staged in the same unit of work as the role write, so
  a change never lacks its entry and an entry never records a change that did not happen.
- **Opening the page is audited** (`platform.roles.open`), because it lists operators' personal data, and each
  account lookup writes a lookup entry with the term masked. If either write fails, no data is shown.

## Behaviour that is not visible

- **Revocation takes effect on the next request.** A change updates the target's security stamp, and the cookie
  validator revalidates on every request (interval zero), so a revoked operator's next page load loses the
  role. A circuit that was already open keeps its cached claims — which is why **this page's own client
  re-reads the caller's role from the store** before honouring any grant or revoke.
- **The last Owner cannot be revoked** — refused in the client and shown disabled in the row.

## Decisions and open items

- **Who is the first Owner?** DEC-138 §5 keeps the seeder granting **Admin** from config and says nothing
  about creating an Owner, while §4 makes Owner the only role that may grant Admin or Owner. Until an Owner
  exists, Admins can manage Support and Operator and nobody can grant Admin or Owner from the product. Left
  open for the owner (raised on #5977); not solved here by inventing a bootstrap key.
- **Widening the existing pages to Support** (DEC-138 §6) is not part of this page: the level policies exist
  (`platform.support`, `platform.operator`, `platform.owner`), and each page adopts them in its own change.
