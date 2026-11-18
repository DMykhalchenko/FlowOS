# Activate a role (`/activate`) — page spec

| field | value |
|---|---|
| **Route** | `/activate` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/ActivateFacetPage.razor` |
| **Layout** | MainLayout (the app frame of FirstRun — header, dock; #8356) |
| **Auth** | auth |
| **Archetype** | Public-Marketing (auth surface) — see [`../account/sign-in/spec.md`](../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/FirstRun.html`, `canvas/BecomeTeacher.html` (+ `BecomeTeacherSlug`, `SlugTaken`, `SlugInvalid`, `City`, `Disc`, `Sending`, `Error`, `Done`), 1440: `DeskFirstRun`, `DeskBecomeTeacher` (+ `Slug`, `City`, `Done`) — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 (soft-gate role activation, page-canon §5) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Entry point for the **soft-gate role activation** flow (page-canon §5 "Role activation"): lets an already-onboarded user activate the Teacher facet and/or the Host facet. Each facet card is independently gated on whether the user already holds that role.

## Component inventory

Title «Вітаємо, {first name}» (`--display`, Cormorant 24/600; 30 at 1440) and subtitle «З чого почнемо?» over three `AssistRow` lines — «Знайти заняття поруч» (`/discover`), «Стати викладачем» (opens the sheet), «Додати своє приміщення» (`/onboarding/host`) — and the line «Можна пізніше — усе це є в Меню.», as FirstRun / DeskFirstRun draw them. The three 1440 role cards carry one glyph per line (22 px, stroke 1.15), as DeskFirstRun draws them. A person whose name is not known gets «Вітаємо» alone. No `AuthDock`; the dock is the app frame's.

**No language switcher and no theme toggle** (#3850). This page carried neither before — except `AccountLayout`'s shared top-right toggle, which #3850 removed from the layout (the wordmark is all the layout renders above the page now). It is not an omission: `/activate` is an **authenticated, focused, mid-flow** surface, the same shape as [`/onboarding/host`](../onboarding/host/spec.md), which has been deliberately toggle-free since owner ruling #2683 — and an authenticated visitor already carries their own stored theme and reaches the app shell's own controls the moment they leave here. The auth funnel's anonymous entry points compose [`AuthLangTheme`](../../components/AuthLangTheme/spec.md); this page does not.

## Behaviour

- **The same block in «Актуальне» (#7363, D16-E2).** A student whose feed is empty over the last ten years and the next year sees `FirstLaunchBlock` — the title, «З чого почнемо?», the three rows and the later line — instead of the plain empty phrase; one booking or class removes it. «Стати викладачем» there is a link to this page, where the sheet opens.

- Reads roles off the cascading `AuthenticationState` (`FlowOSRoles.Teacher` / `FlowOSRoles.Host`).
- **Teacher card:**
  - Not yet a teacher → the row opens the **BecomeTeacher sheet** ([`BecomeTeacherSheet`](../../components/BecomeTeacherSheet/spec.md), #8497): «Що викладаєте», «Публічна сторінка», «Де» as line rows that open in place, one confirm key. A phone shows a bottom sheet with the key in the dock; from 1024 px the page becomes the teacher's pitch on the left and the sheet's rows as a panel on the right (`DeskBecomeTeacher`), the key in the panel. The key posts `POST /account/activate-teacher` with the chosen disciplines, address and city (a full-page POST: it refreshes the auth cookie).
  - Success → the feed with «Меню» up and the toast «Тепер ви викладач. Ваша сторінка flowos.in.ua/p/… · Відкрити» (`/me/feed?teacher_welcome=<slug>`); never `/practitioner/profile`.
  - Refused (address taken meanwhile) → back to `/activate?teacher=slug_taken&slug=…&city=…&discipline=…`: the sheet reopens on the address row with a variant offered, the rest kept; any other refusal shows one line under the rows.
  - Already a teacher → "already active" copy + link to `/practitioner/profile`.
- **Studio/Host card:**
  - Not yet a host → link to `/onboarding/host` (the full wizard, see [`../onboarding/host/spec.md`](../onboarding/host/spec.md)) — activating Host is a multi-step flow, not a single POST like Teacher.
  - Already a host → "already active" copy + link to `/admin/crm`.
- If both roles are already active, an "all set" message replaces the header copy (cards remain, each showing their "already active" variant).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Brief — role membership resolves from the cascading auth-state task, not a network fetch; no skeleton shown, likely imperceptible in practice. |

No other required-states rows apply — this page has no forms of its own (Teacher activation is a single POST with no fields; Host activation is deferred entirely to the onboarding wizard).

## Discrepancies / backlog

- The «Меню» that comes up after activation is the launcher the shell already has (`Release.Shell.MenuBoard` decides its shape); the `Menu` board's «Викладання» list is that flag's work, not this sheet's. The `teacher_welcome` query stays in the address bar, so a reload brings the toast and the menu back once more.
- The slug can be changed after activation (the sheet warns that old links stop working); changing it is `/practitioner/settings`, not this page.
- Host activation is asymmetric with Teacher (a full wizard vs. one click) — intentional per current onboarding design, not a defect, but worth noting for anyone building this page fresh from the spec alone.
