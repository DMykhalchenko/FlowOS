# Account (`/me/account`) — page spec

> **#8861 / D52-N5 (owner 2026-10-27) supersedes this page's layout:** the account is the right part («я») of the one «Меню» panel — boards `DeskMenuPlacesSpace` (+ `Photo`, `Dark`) / `MeOwner` (+ `Photo`, `Dark`), student: `DeskMenuPlacesStudentAll` / `MeStudent`. Places are the left part; «Мій публічний профіль →» and «Налаштування» leave the account (the public page lives only in «Викладання»); `/settings` opens the panel with the right part highlighted; there is no separate account page on desktop. The text below describes what is built today and is rewritten with the code in layers 2–3 of #8861.

> **D46 (DEC-349, owner 2026-10-13):** the header avatar leads here. The items of the old avatar menu live on this screen; «Мій публічний профіль →» is the first row. On this screen the avatar is ringed with `take` and carries `aria-current="page"`; nothing in the dock is highlighted.

| field | value |
|---|---|
| **Route** | `/me/account` (new; D46-N7 keeps every other route and screen as it is) |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Account/AccountPage.razor` |
| **Layout** | `MainLayout` — a personal page in the family of [`/me/notifications`](../notifications/spec.md) and [`/me/whats-new`](../whats-new/spec.md), not a Feed cell and not a Settings ring |
| **Auth** | auth (base `[Authorize]`, no policy) — every role |
| **Archetype** | Settings-like list of line rows; every row is a link or an instant control, nothing is submitted as a batch |
| **Mockup** | the board [`../../../redesign/canvas/NavProfile.html`](../../../redesign/canvas/NavProfile.html) (W29-03) — it is the mockup; no second one is drawn |
| **Эталон** | N/A |
| **Status** | built (#7655) |
| **Trace IDs** | D46-N2, D46-N3, D46-N6, DEC-349 |

## Purpose

One place for what belongs to the person and not to a studio or a role: how the app looks, how it reaches them, how they sign in, which plan the studio is on, and how to leave. Until D46 this was a popover on the avatar (`FlowAccountMenu`) holding four rows; the popover is gone, the avatar is a link.

## Rows, top to bottom (board W29-03)

1. **Identity** — the avatar (64, photo or initial) and the **name as the title** (Cormorant 24/600); there is no separate «Акаунт» h1.
2. **«Мій публічний профіль →»** — a 13/600 take-ink link **under the name**, not a row (boards Profile / NavProfile, #8764); the same destination is also a tile in «Меню».
   **(22j / 22q, owner 2026-10-22, #8337):** shown only to one who teaches (an Active practitioner profile) and leads to the public page `/p/{slug}`; a student has none. `/me/profile` leads here. There is no group «Ролі» for any role — no switch and no activation rows (becoming a teacher is «Меню» and the first run, becoming a host is «+ Створити простір»).
3. **Вигляд** — theme and language as **rows of segments**, every choice visible (`AppearanceSettingsBody Segmented="true"`, #8764): theme «Як у системі / Світла / Темна» (system = nothing stored, the OS preference paints), language «Українська / English» (a form posting `/culture/set`). 44px, 14/600, the chosen one under a 2px take line. The calendar-text switch stays below them (no board of its own). `/settings` keeps the one-button switchers.
4. **Акаунт** — «Сповіщення», «Безпека», «Налаштування» (`/settings`), «Що нового»: one **50px row** each — label, an optional **right value** (13px `--sumi-2`), chevron, a flat `.13` line; **no icon at the left**. The values (board Profile, #8764) are drawn only where the data backs them: «Безпека» shows «ключ доступу» when the person holds a passkey. «Сповіщення» shows where a notification CAN reach the person (owner 2026-10-27, one line in D52): the connected channels minus any the person switched off for every type — «у FlowOS» always, Telegram when the platform bot can actually deliver to the person's active binding (the same question the dispatch worker asks, #12203), Email with a confirmed address, Push with a device — at most two names then «+N», «у FlowOS» first (`AccountChannels`); it is not the per-studio, per-type computation of the settings page. «Що нового» shows «N нових» (bold `--take-ink`; none at zero): the changelog entries of the releases whose window ended after the person last opened «Що нового» (`FlowOSUser.WhatsNewViewedAt`, one date on the account, set when «Що нового» opens). The first read of an account with no baseline takes it and shows none — there is no registration date to count from, so nobody is told the whole history is new. A row with no value draws no empty box. «Розблокувати Pro» and «Платформа» are the same row.
5. **«Розблокувати Pro»** — only for a Host on a non-Pro tenant (`ProUpgradeHref`, resolved by `MainLayout`, null hides the row). Behaviour unchanged from #6490.
   **(#11996):** also for a teacher with no space of her own and no Pro — boards `MeTeacherPro`, `MeTeacherProDark`, `DeskMenuTeacherPro` draw it as a round key with the crown (IconRedraw, D33-I4) after «Налаштування», leading to her plans page `/practitioner/settings/billing/plans` (#11976). A teacher who holds Pro sees no key.
6. **«Платформа»** — only for a platform administrator (`/platform`, #5972). Behaviour unchanged.
7. **«Вийти»** — a real `<form method="post" action="/account/logout">` (#791), the last row, in the warm rose ink (`--rose-ink`) with **no icon and no line**.

## Header contract (D46-N2, N3, N6)

- The avatar is a **link** to this route, not a menu: `FlowAccountMenu` renders `<a class="fam-trigger" href="/me/account">`, 30 px circle in a 44 px hit area, no popover, no JS. `aria-current="page"` and the `take` ring while the route is `/me/account`.
- The «Вхідні» key shows the **bell** (`FlowIcon bell`, D33-I), not the envelope; its accessible name is «Вхідні, N нових» when there are unread items and «Вхідні» when there are none. The visible badge is `aria-hidden` so the count is not read twice.
- Tab order on the phone: wordmark → role badge → search → «Вхідні» → avatar → content → dock.

## Required states (page-canon §8)

The page loads three things itself: whether the person has a passkey, which channels are reachable and how many changelog entries are new (a per-operation scope read of `UserManager`, never the circuit's shared context). The name, photo and gated rows come from the shell (`AccountSurface`). There is no loading, empty or error state to draw; a row that does not apply is absent, not disabled.

## Not here

The role/facet switch stays in `FlowRoleBadge`. The dock is not changed. The desktop rail (D46-N4/N5) is a separate component behind a default-off flag.
