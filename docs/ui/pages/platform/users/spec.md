# Users — person lookup and duplicate identities (`/platform/users`) — page spec

| field | value |
|---|---|
| **Route** | `/platform/users` (optional `?q=` — the lookup term, so a result can be linked to and reloaded) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Users/UsersPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states* |
| **Archetype** | Tenant-Desktop — a lookup and a report, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (page-canon §8a; sibling: [`../privacy-requests/spec.md`](../privacy-requests/spec.md)) |
| **Status** | spec-done — **read-only slice** (#5879, parent #5878); no repair action, see *What is NOT here* |

## Purpose

Two questions an operator could answer only with hand-written SQL on production after a `pg_dump`
(flowos-ops#1984, two data repairs on 2026-09-10 and a third still open):

1. **Which accounts answer to this person?** — given a phone, an email or an account key.
2. **Which numbers, and which Telegram users, are held by more than one account?** — before a person
   hits it and reports a broken sign-in.

The incident that motivates this is a pair: account A (email-shaped key, has an email and a password,
holds the number) and account B (phone-shaped key, no email, no password, holds the same number). Phone
sign-in resolves to **B**, the empty one. Nothing in the product reported the pair — there is no unique
constraint on `PhoneNumber`, and `AccountPhoneConflictLookup` returns one holder per call and only at the
moment a *new* account is being made. And FlowOS#5876: one Telegram user with ACTIVE platform bindings
for two actors, because activation revokes only the same actor's bindings.

## Why this is not a feed cell

Same reason as [`/platform/privacy-requests`](../privacy-requests/spec.md) and
[`/platform/legal`](../legal/spec.md), and it applies harder here: a feed cell is a role-scoped cell in
the Стрічка ring, the ring is built from **facets**, and `PlatformAdmin` is authorization, not a facet
(#2583, DEC-075). A platform administrator signed in as a Host would see other studios' people in the
**Host's** ring. This page is *specifically* about people who belong to no one studio.

## What is NOT here — and why it is a decision, not an omission

**No repair action of any kind**: no merge, no retire, no delete, no edit of a key/number/binding, no
"sign in as". Merge vs retire is a product decision that needs a DEC first (flowos-ops#1984, item 1),
and the epic (#5878) gates every repair on one. Two rules follow from that and are part of this spec:

- **An empty account is not a deletable account.** The emptiness indicator (below) is information about
  what the product can see, not permission to act. The page never offers a next move on a row.
- **Nothing on this page changes state**, so the only writes a lookup causes are its own audit record.

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · one
**line-field** (§4a) for the search · flat divided rows · status **pill** (dot + text). No **Plate**, no
card-fills, no filter pills, no Inspector, no table, no action dock (there is no action).

- **Header** — «Користувачі» + a muted count line that states the report's state first
  («2 номери й 1 Telegram у кількох акаунтах» / «дублікатів немає»).
- **Search line-field** — one field, «Телефон, email або ключ акаунта», submitted with Enter or the
  field's trailing key. **Not per keystroke**: every lookup is audited, and an audit row per keystroke
  would bury the real ones.
- **«Знайдені акаунти»** — present only after a lookup. One row per account.
- **«Дублікати»** — always present, two groups: «Номери в кількох акаунтах» and «Telegram у кількох
  акаунтах». Each group heading over rows; each row is a duplicated value and, under it, its accounts as
  the same account row used above.

### Account row anatomy

```
[ Ключ: email        ·  olena@example.com                                 ]
[ Пароль: є · Email: є · Номер: підтверджено · Telegram: 1 активний      ]
[ ● Має дані                                                             ]

[ Ключ: телефон      ·  +380 •• ••• 34 21                                 ]
[ Пароль: немає · Email: немає · Номер: підтверджено · Telegram: 1 активний ]
[ ● Порожній                                                             ]
```

- **What identifies a row** — the key **shape** («email» / «телефон» / «інший»), the email when there is
  one, and the masked phone. page-canon forbids a raw GUID, and the GUID would not help an operator
  anyway; the shape plus the email/phone is what tells two accounts of one person apart. **No creation
  date**: `FlowOSUser` has none (`IdentityUser` stores no such column, and none of the identity tables
  do), so showing one would mean a migration with an invented backfill for existing accounts. An earlier
  draft of this spec promised «створено …»; it was dropped when implementation found the data absent
  (#5879). A row with an active Telegram binding shows its activation date, labelled «Telegram з …» so it cannot read as the account's own age — that one is stored.
- **Facts, not flags**: password yes/no, email yes/no, number confirmed/unconfirmed, count of ACTIVE
  Telegram bindings. Words, never colour alone.
- **A phone and a Telegram id are masked** to the last four digits. The operator typed the number in the
  lookup, so nothing is hidden from them that they did not already hold; the duplicates report has no
  such typed term, so it shows the mask and groups by full value. Last-four masking is the ratified floor (owner, 2026-09-21).
- **Nothing that the operator role is not already allowed to see** is added: an email is already shown on
  [`/platform/privacy-requests`](../privacy-requests/spec.md); no password hash, no token, no OAuth
  subject, no message content, no tenant-private data.

## The emptiness indicator

A per-account tri-state, «Порожній» · «Має дані» · «Невідомо» — dot + text, the dot carrying the colour
and the text always `--sumi-2` (the AA rule from [`../legal/spec.md`](../legal/spec.md)).
«Невідомо» has its own dot (`--sumi-4`, hollow) so it never reads as either of the others.

**Unknown is not a claim** (AGENTS.md → *Evidence*). «Порожній» is asserted only when **all** hold:

1. **Every registered probe answered.** A probe that threw, timed out, or found its scope unresolvable
   makes the whole account «Невідомо» — never «Порожній», never quietly skipped.
2. **Every probe returned zero.** Any non-zero → «Має дані».
3. **The control passed.** The same probe set is run against the operator's own account, and the
   identity probe must return non-zero for it. If it does not — wrong scope, a query that matches
   nothing — **every** indicator on the page degrades to «Невідомо» and the page says why in one line.
   A probe that has never been shown able to answer "non-zero" is not evidence.

**The probe registry is the whole design, and it is enforced, not remembered.** The person is
referenced from about fifteen bounded contexts, each with its own `DbContext` that cannot join another
(module boundaries), so the count is **composed in the Web layer**: one probe per source, each resolved
from its **own fresh `IServiceScopeFactory` child scope** (ADR-0014 — the circuit-scoped `DbContext`
race). The probe set is a registry, and two tests keep it honest:

- **Registry completeness (architecture test).** Every EF entity carrying a person reference —
  `PlatformActorId`, `actor_id`, `subject_id` with a person kind, `linked_actor_id`, `client_id` reachable
  through CRM — is either in the registry or in an **explicit exclusion list with a stated reason**. A
  new such entity that is in neither fails the build. Without this the indicator silently goes stale the
  first time a module adds a table, and «Порожній» becomes false with no signal.
- **Per-probe non-zero control (integration test).** Seed one actor with one row in each registered
  table; assert each probe returns non-zero. This is the mutation control the runtime control cannot be:
  it proves each probe *can* answer "has data", which a run on one operator's account cannot.

**Client-scoped modules go through CRM.** `client_id` in CRM, Booking, Attendance, Memberships,
Gamification, LearningPaths and Shop is a module-local client id, **not** an actor id. The probe first
resolves the person's client ids through `crm.clients.linked_actor_id` (one person may be a client of
several studios); if that resolution fails the client-scoped probes answer «unknown», not zero.
Payments and Booking also carry a `PlatformActor` kind that is queried directly.

**Sources that must be settled before code, not during it** — the inventory (below) could not verify
them, and each is either added to the registry or excluded with a reason in the implementation PR:
OpenIddict subject columns · Attendance `subject`/`from_subject`/`to_subject` · `NotificationRequest` /
`NotificationPreference` recipient · `TelegramBindingAdoptionCode` actor column · the CRM
consent-related columns · tenant-owner membership (`FlowOSUser.tenant_id` / roles, not a `Tenant`
column). Until then the indicator cannot honestly say «Порожній» for any account.

## Duplicates — what counts

- **A number held by more than one account** — `PhoneNumber` matched across
  `AccountPhoneKey.EquivalentStoredForms()`, not by string equality (the same number is stored in more
  than one form; matching one form would produce the wrong answer, which is the flowos-ops#1984
  near-miss with `UserName` vs `PhoneNumber`). Confirmed and unconfirmed holders are both listed and
  labelled: an unconfirmed holder is still a door that resolves to the wrong account.
- **A Telegram user with an ACTIVE platform binding under more than one actor** — the FlowOS#5876
  shape. Revoked bindings do not count; a person who re-verified and left an old row behind is not a
  duplicate.
- **A number or Telegram user held by exactly one account is never listed.** The group is a report of
  the defect, not a directory.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8 — and, specific to this page:

- **no match** — a lookup that finds nothing: «Акаунтів за цим запитом не знайдено». Not an error, and
  it says what was searched *as* («телефон», «email» or «ключ»), because a phone typed in a form the
  parser rejected must not read as "no such person".
- **duplicates: none** — the *good* state, like the privacy queue's empty: «Дублікатів не знайдено», no
  call to action. It states when it was computed; a report that cannot say when is a claim about now
  made from earlier.
- **duplicates: error** — the report failed to compute. Says so, with a retry. It must **not** render as
  «дублікатів немає»: a failed check is not an empty result (the same rule as the indicator).
- **permission-denied** — a signed-in Host reaching the route. Says the platform, not the studio, owns
  this surface; links back to `/me/feed`. The policy is evaluated in-page through `IPlatformAdminGate`
  → `IClientPermissionCheck`, for the reasons and with the same mechanism as
  [`../privacy-requests/spec.md`](../privacy-requests/spec.md) → *Required states*, and it gates **every
  data call**, not merely the render.

## Behaviour

- **Data** — two queries, no commands: `FindPersonAccountsQuery(term)` and `ListDuplicateIdentitiesQuery`.
  Neither writes person data. The duplicates query runs on page load; the lookup runs on submit.
- **Client** — `IUsersAdminClient`, a Web-layer client resolving its handlers per call from a fresh
  `IServiceScopeFactory` child scope (ADR-0014, `WebClientScopeIsolationGuardTests`), separate from any
  person-facing client because the split is what keeps a platform-admin-only query off the person's own
  surface (the `PrivacyRequestAdminClient` precedent).
- **Term parsing** — the term is classified as phone (through `AccountPhoneKey`), email, or account key.
  Ambiguous input is tried as each in turn rather than guessed; the no-match state says which were tried.
- **Bounded** — a lookup returns at most a fixed cap of accounts and says «показано N з M» when it
  truncates. A capped list that reads as complete is the defect named in AGENTS.md → *Evidence*.
- **Responsive** — one column at every width. Under 640px the account row's fact line wraps rather than
  truncating, since the facts are the row's whole point. Every control ≥44px hit area, 16px body text.

## Audit — every lookup is recorded

**There is no read audit today.** `admin_audit_logs` is tenant-keyed and written only on tenant
lifecycle and settings changes; it does not record reads and has no way to hold a platform-scoped one.
This page therefore has its own **platform-scoped audit table**, separate from `admin_audit_logs` (owner ruling, 2026-09-21): it lives in `PlatformDbContext` as a platform-owned record, not a tenant one. Making `AdminAuditLog` platform-capable was rejected — its `TenantId` is required, and `INullableTenantOwned` is DEC-109's narrow exception, not a general licence. Which scope marker and guard apply (most likely `IPlatformGlobal`, DEC-075/#3554, else a DEC-115 register row) is confirmed by the implementation PR, which also needs the DEC entry naming the table.

What is recorded, and what deliberately is not:

- **Recorded**: the operator, the time, the kind of term (phone/email/key), how many accounts matched,
  and the **ids of the matched accounts**. That answers "who looked at whom", which is what an audit is
  for.
- **Not recorded**: **the raw term.** A phone or an email typed into a lookup is itself personal data;
  writing it into an administrative log duplicates it into a place with no retention rule. (The privacy
  domain already holds this line: the subject is deliberately kept out of administrative records.)
- The duplicates report is audited as **one event per load**, not per row.
- **Retention: 24 months, rolling** (owner ruling, 2026-09-21), then the row is deleted by a sweep worker of the existing kind; the period is one constant, not a migration. A row whose matched account was later deleted keeps the id — the operator and the fact of access survive, and the id no longer resolves to a person. 12 months is a default the owner chose, not a legal norm; a different requirement changes the constant.
- The audit write happens **with the read, in the same request**, and a lookup whose audit write failed
  returns no result: an unaudited read of a person is exactly what this record exists to prevent.

## Decisions and open items

**Decided (owner, 2026-09-21):** masking floor is the last four digits; the audit record is its own
platform-scoped table; retention is 24 months rolling.

**Recorded as DEC-135** (`docs/domain/decision-log.md`): the audit table, its `IPlatformGlobal` scope, what
it holds and does not, and the 24-month retention.

**Slicing (#5879).** The page ships in two slices, and the first is correct rather than partial: lookup,
duplicates, audit, retention and the PlatformAdmin gate land first, with **every** account showing
«Невідомо». That is what the rules above require while the probe registry does not exist — «Порожній» is
asserted only when every registered probe answered. The registry, its per-module probes and the two tests
that keep it honest are the second slice, and the page carries a one-line note saying so until then.

**Still open:**

1. **The repair semantics** — decided in DEC-136 (#5974): the phone-keyed account survives, only sign-in
   methods move, only a provably empty account is retired. Still out of this slice by design (#5878); the
   repair actions are #5975.

## Discrepancies / backlog

- **`flowos-ops#1984`'s open item** (the empty phone-keyed account) is *found* by this page and
  *repaired* by nothing here — deliberately.
- **FlowOS#5876** (activation revokes only the same actor's bindings) is a defect this page *reports*;
  fixing it is that issue's, and once fixed the Telegram duplicates group should empty by itself. A
  group that stays populated after #5876 ships is evidence the fix is incomplete, which is a use of
  this page its author should expect.
- **`FlowAccountMenu`** gains a «Користувачі» entry in the `/platform/*` group with the implementation
  (`components/FlowAccountMenu/spec.md` → #5612) — the routes were unreachable by anything but typing
  until that group existed, and a page added without its entry repeats the defect.
