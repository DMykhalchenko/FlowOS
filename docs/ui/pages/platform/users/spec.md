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
| **Status** | spec-done — read-only slice (#5879), **repair actions** (#5975, parent #5878) per DEC-136, and **account controls** (#5976) per DEC-141; see *Repair actions* and *Account controls* |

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

The read-only slice (#5879) shipped with no action. **DEC-136** has since ratified two *repair* actions, and
they are the whole set of repair actions (*Repair actions* below); **DEC-141** adds five *account controls*,
which are a different thing — they change whether and how an account can be used, not which account a
person is (*Account controls* below). Everything else stays absent: **no full merge, no delete, no edit
of a key / number / email, no move of bookings, memberships, payments, consents or a practitioner profile,
no "sign in as"**. Two rules still hold and bound the repair actions:

- **An empty account is not a deletable account by itself.** «Порожній» is information; the action is
  offered only where DEC-136 allows it, and is re-proved server-side when it runs.
- **An account with data is left alone** in this slice («Має дані»). A separate DEC is written if a real
  case of that kind turns up (DEC-136 §2).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · one
**line-field** (§4a) for the search · flat divided rows · status **pill** (dot + text). No **Plate**, no
card-fills, no filter pills, no Inspector, no table, no action dock — the repair actions and the account controls are per-row keys opening one confirmation sheet (*Repair actions*, *Account controls*).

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

## Repair actions (#5975, DEC-136)

Two actions, both reached from a **duplicate group row** (never from a lookup result alone, never from a
single account that is not part of a reported pair). Both need a **reason** and write **one operator audit
entry**.

### A. «Прибрати порожній акаунт» — retire the empty account of a phone pair

Offered under a «Номери в кількох акаунтах» value that has **exactly two accounts**.

- **Survivor** = the phone-keyed account (DEC-116). **Retired** = the other one. The operator does not pick.
- **Moves to the survivor: only the ways of signing in** — external logins, the email, the platform
  Telegram binding (DEC-136 §3). Nothing else moves, because a provably empty account has nothing else.
- **Eligibility — the action is enabled only when all hold**, and otherwise the row states which one fails
  instead of hiding the action:

| Condition | Not met → row says |
|---|---|
| the survivor is phone-keyed | «Жоден з акаунтів не має ключа-телефону — прибрати нічого» |
| the other account is **«Порожній»** | «Має дані» → «В акаунті є дані — у цьому кроці його не чіпаємо»; «Невідомо» → «Порожність не підтверджено: {причина}» |
| the two are different accounts | (cannot occur from the report; refused server-side anyway) |

  **The action is never offered on a guess** (DEC-136 §4): «Невідомо» makes it disabled with the reason,
  not merely a warning on an enabled key. There is no "retire anyway".
- **Server-side re-proof.** The confirm re-runs the whole emptiness check (registry, zero counts, control)
  in the request that acts. The indicator the operator saw is a hint; it is never the authority. If the
  state moved since the page rendered, the action is refused and the page re-reads.
- **Order inside one transaction**: re-prove empty → revoke the retired account's Telegram binding (so
  DEC-132's guard is satisfied, not bypassed) → move email and external logins → the survivor takes the
  binding → retire the account → write the audit entry. Any step failing rolls back all of it; **an
  unaudited repair does not happen**, the rule *Audit* already sets for reads.
- **Retire** disables the account's sign-in and frees its keys; it does **not** delete the row (the audit
  entry's account ids must keep resolving to something).

### B. «Відкликати Telegram-привʼязку» — revoke one platform binding of a Telegram pair

Offered on each **account** row under a «Telegram у кількох акаунтах» value (the FlowOS#5876 shape) — the
`RevokePlatformTelegramBindingByOperator` command. Independent of emptiness: it removes one door, not an
account. Not offered for a binding that is the **only** active one for its Telegram user — that is a
working sign-in, not a defect, and a lone-binding revoke is out of this slice.

### Confirmation — one surface, both actions

Phone: a **bottom sheet** (canon: sheets, not dialogs, on a phone); ≥ tablet: a centred dialog ≤ 640px.
Contents, in order: the action's name · **both accounts** as the same account row with their emptiness
indicators · a plain statement of what will move / be revoked and what will not · **Reason** (a §4a
line-field, required, ≥ 10 characters, stored in the audit entry) · one primary key, «Прибрати» /
«Відкликати», disabled until a reason is typed · «Скасувати». The primary is destructive: it is never
pre-focused and never the Enter default of the reason field.

### After the action

The sheet closes onto the page with a one-line result («Акаунт прибрано. Вхід через email тепер веде на
акаунт з телефоном.»); the duplicates report **re-runs** and the pair is gone (DoD of #5975). If it is not
gone, the page says so rather than showing success. The audit entry records the operator, time, action,
both account ids, the reason, and — for A — which sign-in methods moved; **no raw phone, email or Telegram
id** (the *Audit* rule for terms applies to anything typed or shown).

### Refusals (typed, each has a domain test)

| Key | Meaning |
|---|---|
| `identity_repair.not_platform_admin` | caller is not `PlatformOwner`/`PlatformAdmin` (a Host is refused, every call) |
| `identity_repair.reason_required` | empty or too-short reason |
| `identity_repair.no_phone_keyed_survivor` | neither account is phone-keyed |
| `identity_repair.account_has_data` | the retired candidate is «Має дані» |
| `identity_repair.emptiness_unknown` | «Невідомо» — a probe failed, or the control failed |
| `identity_repair.not_a_pair` | the value no longer has exactly two accounts |
| `identity_repair.binding_not_active` | B: the binding was already revoked |
| `identity_repair.binding_is_only_active` | B: it is the sole active binding for that Telegram user |

The keys are a proposal for the implementation to confirm; the **set** is what DEC-136 requires.

## Account controls (#5976, DEC-141)

Five actions on **one account**, reached from the **account row in «Знайдені акаунти»** — the lookup
result, the one place the operator has chosen an account on purpose and which is already audited as a read.
The repair actions above stay reachable **only** from a duplicate-group row; the two sets never share a row
context, so each decision has one home. Duplicate-group rows show the new state words but no control keys;
an operator who wants to lock one of a pair searches for it.

| Key | Shown when | Effect |
|---|---|---|
| «Заблокувати» | not locked | sign-in denied, sessions ended, the person told (below) |
| «Розблокувати» | locked (by an operator) | sign-in allowed again, the person told |
| «Вийти всюди» | always | every session of the account ends; the person can sign in again |
| «Позначити внутрішнім» | not internal | the account is marked as operated by the platform (#5423) |
| «Зняти позначку» | internal | the mark is cleared |

Never more than three keys on a row. **Authorization**: the page's existing in-page `PlatformAdmin` gate,
on every call. DEC-138 places these five at Operator; they drop to that role when its policy lands, with no
change to this spec. **A control the operator may not use is disabled with its reason on the row, not hidden**
(the rule of *Repair actions* → *Eligibility*).

### Row states

Two new pills in the existing dot + text form, text always `--sumi-2`:

- **«● Заблоковано»** with a sub-line «Причина: …». For a compromise lock the sub-line reads «підозра на
  компрометацію» — this page is operator-only; the person never sees that word.
- **«● Внутрішній»** with the reason as a sub-line.

An account that is neither shows **nothing** — no «Активний», no «Звичайний»: absence is the default. These
are state, not fact, so they are **not** added to the fact line. The emptiness pill stays beside them.

### Confirmation sheet

The repair sheet, unchanged in shape: a bottom sheet on a phone, a centred dialog ≤ 640px from tablet up;
the action's name · **the one account** as the same account row · a plain statement of what will and will
not happen · **Reason** (§4a line-field, required, ≥ 10 characters) · one primary key · «Скасувати». The
primary is never pre-focused and never the Enter default of the reason field, and stays disabled until the
form is complete.

**Lock adds exactly one control above the reason** — a required two-option choice, «Чому блокуємо», as the
canon `OptionPicker` (two options render inline; no bespoke radio). **Nothing is preselected**, and the
primary stays disabled until one is chosen:

| Option | Statement under it | The reason field's label |
|---|---|---|
| «Порушення / інша причина» | «Людина отримає повідомлення з цією причиною й контактом підтримки» | «Причина (її побачить людина)» |
| «Підозра на компрометацію» | «Людина отримає нейтральне повідомлення без подробиць. Причина лишається лише в журналі» | «Причина (лише в журналі, людина її не побачить)» |

One reason field, whose label follows the choice. Under it the sheet **quotes the exact message the person
will receive** — for the first option it includes the typed text, which also shows the operator that text is
not private; for the second it is the neutral text. The sheet then states the **channel** — «Повідомлення
піде на email» / «… у Telegram» — or, when the account has neither, «У акаунта немає email і Telegram —
повідомлення не буде». Silent non-delivery is the failure this line prevents.

The other four use the same sheet with no variant. **«Вийти всюди»** says «Усі сеанси буде завершено; людина
зможе увійти знову»; on the **operator's own row** it adds «Це завершить і ваш поточний сеанс». **«Розблокувати»**
says that the person will be told «доступ відновлено». Lock says «Активні сеанси буде завершено».

### Refusals

The row states the failing condition instead of hiding the key (compare *Repair actions*):

| Key | Row says |
|---|---|
| `identity_control.cannot_lock_self` | «Свій акаунт заблокувати не можна» |
| `identity_control.cannot_lock_last_platform_owner` | «Це єдиний власник платформи — заблокувати не можна» |

Both are **re-proved server-side in the request that acts**; the indicator the operator saw is a hint, never
the authority. If the state moved since the page rendered the action is refused and the page re-reads. The
other keys: `identity_control.not_platform_admin`, `.reason_required`, `.compromise_choice_required`
(a lock with no kind chosen). The set is what DEC-141 requires; the spelling is for the implementation to
confirm.

### After the action

The sheet closes onto the page with a one-line result («Акаунт заблоковано.», «Сеанси завершено.» …) and the
lookup **re-reads**, so the row shows its new state. If the state is not the expected one the page says so
instead of showing success. **One operator audit entry per action, written in the same unit of work as the
change** (`platform.users.lock` · `.unlock` · `.sessions_end` · `.internal_mark` · `.internal_clear`),
carrying the operator, time, action, account id and the reason; **no raw phone, email or Telegram id**.

### What the person sees

Not on this page, but part of the same decision (DEC-141), so it is recorded here:

- **The message on lock and unlock** goes to the account's email or, failing that, Telegram. A `Compromise`
  lock sends the neutral text and no detail. The support contact quoted is the email `/contacts` publishes
  (DEC-141 §9), or, where none is configured, a pointer to `/contacts`. Which channel wins when both email
  and Telegram exist is **open** (DEC-141 §10).
- **Sign-in.** The locked message is shown **only after the correct password**; a wrong password gets the
  ordinary invalid-credentials error, so nothing can be learned about an account by typing its identifier.
  Two new authored codes join the existing brute-force `locked` (whose «спробуйте через 15 хвилин» stays true
  only for that case): one for a `Violation` lock (reason + support contact), one for `Compromise` (neutral).
  The reason is read server-side and never travels in a query string (#5201). Specified in
  [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md).

### Not part of this slice

DEC-139's **hiding layer** — the `AccountLock` aggregate that also removes a person from feed, schedule and
discover — is a follow-up. This lock denies sign-in and ends sessions; a locked person is **not** yet hidden
from other people's surfaces, and this page must not imply that they are.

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

- **Data** — two queries and, from #5975, two commands (`RetireEmptyDuplicateAccountCommand`, `RevokePlatformTelegramBindingByOperatorCommand`; names for the implementation to confirm). The queries: `FindPersonAccountsQuery(term)` and `ListDuplicateIdentitiesQuery`.
  Neither query writes person data. The duplicates query runs on page load; the lookup runs on submit.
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

**Recorded as DEC-136:** the repair semantics — phone-keyed survives, retire never merge, only sign-in
methods move, retire only when provably empty.

**Still open:**

1. **The probe registry (slice 2 of #5879) gates action A in practice.** Until it exists every account is
   «Невідомо», so A is refused everywhere by design. Action B does not depend on it.
2. **The flowos-ops#1984 shape is refused by DEC-136 as written.** There the phone-keyed account is the
   *empty* one and the email-keyed one has data; §1 makes the phone-keyed account the survivor and only the
   other may be retired, so nothing is retirable. Whether a data-bearing email-keyed account should ever be
   retired in favour of moving *its data* is exactly the "separate DEC" §2 defers. Flagged for the owner.
3. **The audit write target.** Each action's entry (with its reason) goes to the operator audit trail; #5971 (the central trail) is unbuilt, so the implementation needs it — or DEC-135's interim table — before it can ship.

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
