# FlowLanguageSwitcher — spec

| field | value |
|---|---|
| **Type** | `FlowLanguageSwitcher` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowLanguageSwitcher.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §9 |
| **Vocabulary** | *(chrome control)* |
| **Board** | `canvas/Profile.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

OS-style language cycle — shows the **active** language as a short badge and cycles to the next on click (`en` ↔ `uk`). A native `<form method="post" action="/culture/set">` with a `returnUrl`, so it works without JS.

## API

No parameters — self-contained (reads `CultureInfo.CurrentUICulture`, posts the next culture).

## Behaviour

- **Badge label decoupled from culture code:** `uk` is the submitted ISO value, but the badge reads **`UA`** (Ukrainian); English = `EN`.
- `title` shows `Current → Next` native names (Українська / English); `aria-label` states the active language.
- Cycles the `Cultures` list; `returnUrl` round-trips back to the current page after the POST.

## Composition

- **Composed by:** `AppearanceSettingsBody` (authenticated settings — Practitioner/Admin/Student `SettingsPage`, default cycle badge, matches every other row's single-control action slot), `LandingLayout` (public), and the seven Account auth pages (`Separated="true"`).
- **On the public surface, `LandingLayout` composes it — once, for every page it wraps** (#3600, `.lp-lang-tray`); pages under that layout must not add their own. It is therefore the *only* locale control an anonymous visitor has, which is what makes its placement load-bearing: the tray is `position: fixed` at `z-index: 20`, and a page with its own top chrome both has to lose to it in the stacking order and keep its own controls out of its ~50px corner. Shipping it at an equal index left the homepage — the page that used to own this control — unable to switch language at all (#3614). Rules in [`../../page-canon.md`](../../page-canon.md) → *Layout-selection matrix*; guarded live by the `locale-switcher-reachable-on-every-public-page` claim, since neither failure is observable to a component test.
- **Two visual variants, kept deliberately (#4035).** The compact cycle badge is the only fit for chrome under real space pressure — the landing nav bar has to fit wordmark + links + switcher at 390px (`LandingLayout.razor`, #3589). `Separated` (EN | UA) is the auth canon for the seven Account pages (`SignInPage`, `SignOutPage`, `ForgotPasswordPage`, `ResetPasswordPage`, `VerifyEmailPage`, `CompleteFacebookSignupPage`, `TenantUnavailablePage`), set by owner decision #2120/#2129 and reaffirmed across #2656/#2734/#3600/#3849/#3924/#3929/#3969: a dedicated screen with room to spare, where a first-time visitor in an unknown locale sees both options at once. The two are **not** the same decision as the Account pages' nested-form constraint — that is already solved structurally, by placing the switcher in its own `auth-util` row, a sibling of the page's `<form>`, never nested inside it.

## Order and separator of the separated variant (owner 2026-10-26)

The separated variant reads **«UA · EN»** — Ukrainian first, a `·` between — as the boards write it (`LandingHero`, `LandingPhoneMenu`), not «EN | UA». The order and the separator belong to the component, so every surface that shows both languages (the public bar and its phone menu, the auth pages) changes together. The active language is still emphasised and disabled, the other one submits. The cycle badge is unchanged. The language that can be pressed reaches a **44×44 hit area** through an invisible `::after` (D41, #11475) while the 13 px text stays as drawn; the active, disabled one gets none, so the overlap never takes a tap meant for the other. `FlowLanguageSwitcherOrderTests` pins the order, the separator and the active mark; the older notes below that write «EN | UA» describe the layout before this change.

## Discrepancies / backlog

- Two-culture cycle (`en`/`uk`); if more languages are added, a cycle button becomes unwieldy → consider a picker (`FlowSelect` custom listbox) beyond ~3. (#1884)
- **WCAG AA contrast fix (#3393)** — `.flow-lang-opt` (the `--sep` variant's off-state option, e.g. sign-in's `EN | UA`) used `--sumi-4` — 1.78:1 light / 2.04:1 dark, far under 4.5:1. Re-pointed to `--sumi-2`; hover moved from plain `--take` to `--take-ink` for the same reason.
- **The `|` between the two options (#6704)** was `--sumi-4` at `.55` opacity — the same token #3393 removed from the options themselves, and worse: `--sumi-4` is not a text colour at any size, and in dark it is #504a3e on a near-black paper, so the divider disappeared into the background in both themes (owner review, public bar, 2026-09-30). Re-pointed to `--sumi-3` with no opacity: 4.53:1 light / 5.75:1 dark against the page background (measured on the live page). Also note: the public bar (`LandingLayout`) now uses the `Separated` form beside the theme toggle (#6693), not the cycle badge the bullet above describes.
