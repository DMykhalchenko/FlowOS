# Audit — the second bottom dock (#9340, layer 1/4)

Owner report 2026-11-02: from 1024 px a surface with actions draws a dock at the bottom of the screen beside the desktop rail; on a phone some pages carry a second bottom element over the navigation dock. Board canon: on desktop the actions of a surface sit at the foot of its panel (`DeskActual`, `DeskMyStudentsMore`), on a phone they go into the one dock (DEC-189 C3, DEC-202).

## Method and limits

- Stand: `main` at the start of the audit, demo seed, the 20 release flags that staging ships on (`Release__Account__TelegramSignIn` off), a scratch database. Accounts: `s2.student`, `s2.teacher`, `s7.host`, `dev-owner` (platform).
- Every route without a parameter (94 of them, grouped by the account whose area it is) was opened at 390×844 and 1440×900 and every visible `position: fixed|sticky` element whose bottom edge is within 140 px of the viewport bottom was recorded, together with whether `.dock-wrap` is displayed and carries `has-context`. Control: the dock itself is seen on 89 of 94 pages at 390 and on 21 at 1440, so the probe can answer both «present» and «absent».
- **Not covered, and so not claimed:** routes with a parameter (`/s/{Slug}/buy/…`, `/events/{SlotId}/book`, …); detail panels and sheets that open on a click on a data row (the first-row click heuristic reached settings rows, not entities, on 25 pages and found no row on 16); the transient `cc` cookie banner (seen on public pages only). The per-surface table below is therefore static.
- Wording: «second dock» = `.dock-wrap` displayed at ≥1024 px with the rail on.

## Desktop (1440 px): 21 routes draw a second dock

All of them are form / create surfaces that call `ShellDockState.Enter`; `has-context` is set, `.flow-shell--rail .dock-wrap:not(.has-context)` no longer hides it, and the keys float at the bottom of the screen (see the attached «before» shot of `/practitioner/events/new`: «Скасувати · Створити»).

| Account | Routes |
|---|---|
| host | `/admin/bookings/new`, `/admin/content/new`, `/admin/crm/new`, `/admin/learning-paths/new`, `/admin/memberships/new`, `/admin/memberships/plans/new`, `/admin/payments/checkout`, `/admin/schedule/import`, `/admin/schedule/new` |
| teacher | `/practitioner/content/new`, `/practitioner/events/new`, `/practitioner/host-leases/new`, `/practitioner/instructors/new`, `/practitioner/learning-paths/new`, `/practitioner/media-library`, `/practitioner/spaces/new`, `/practitioner/spaces/new-hall`, `/practitioner/students/invite`, `/practitioner/venues/new` |
| student | `/me/feedback`, `/onboarding/host` |

Every other probed route at 1440 shows no dock (the rail replaces it). The master-detail panel `.fmd-detail` is itself fixed and is the panel, not a second element.

## The mechanism, per caller (static)

40 files call `ShellDockState.Enter` (49 call sites). `DockContext.HiddenOnDesktop` is set by **4 files**: `ClassPlaceDetail`, `ClientDetail` (only when not editing — `!_editing`), `TeacherStudentsPage`, `TeacherStudentCardPage`. The other 36 — among them `EventDetail`, `SlotDetail`, `BookingDetail`, `PaymentDetail`, `StudentDetail`, `SpaceDetail`, `FlowWizardShell`, `FlowCreatePanel`, `LearningPathEditor`, `RecordPaymentSheet`, the settings bodies and every other `*Detail` — leave it off, so on desktop they draw the dock. Panel hosts that exist today: `FlowMasterDetail`, `FlowSheetPanel`, `FlowWizardShell`, `FlowCreatePanel`.

## Phone (390 px): elements other than the dock

| Element | Where | Reading |
|---|---|---|
| `ff-fab` (the filter key, `FlowFilter`) | 19 pages: `/me/feed`, `/me/bookings`, `/me/history`, `/calendar`, `/admin` and 9 more admin lists, 6 practitioner pages | sits above the dock, right-aligned; a second bottom element by DEC-189 C3 unless a board draws it — to be settled with the design chat, not assumed a bug |
| `fb-dock` | `/feedback` (public `FeedbackPage`, own fixed bottom bar) | its own bar; not under `MainLayout` navigation |
| `cc` (cookie banner) | public pages | transient, consent, out of scope |

No page under `MainLayout` was found pinning its own bottom bar over the dock in the 94 routes; the `BookingPage` / `VenuelessBookingPage` / `ConversionFormPage` / `ActivateFacetPage` bars (parametric routes, not probed) remain unmeasured.

## Layers that follow

2. Desktop, one mechanism: a panel host at ≥1024 px draws the keys of the current `DockContext` at the foot of its panel; `HiddenOnDesktop` becomes the default and the flag is removed. A surface with no panel on desktop goes to the design chat.
3. Phone: pages with their own fixed bottom bar move into `ShellDockState`; the filter key question is settled first.
4. Guard test: under `MainLayout` no `position: fixed` + `bottom` except `FlowDock`.

## Layer 3 (phone) — what the survey and the owner's answers settled

- **No page under `MainLayout` draws its own fixed bottom bar.** The 94 routes show none at 390 px, and a second read of the CSS for `position: fixed | sticky` + `bottom` / `inset` finds only: sheets and their scrims (`FlowSheetPanel`, `LauncherSheet`, `.fmd-detail` as a sheet), the dock itself, toasts and banners, `FlowPanelActions` (not drawn below 768 px), and public pages under `LandingLayout` (`BookingPage`, `VenuelessBookingPage`, `ConversionFormPage`, `FeedbackPage`), which have no navigation dock. `.ven-dock` / `.hrs-dock` are `FlowPlate`s at the foot of a `FlowSheet` — the sheet's own canon (§4d), not a second dock. The first survey's probe skipped a `sticky` bar that is not flush with the viewport bottom; the CSS read above is what covers that gap.
- **The filter FAB is not a second dock** (owner 02.11; boards `FeedFan`, `FeedNarrowedDark`, `Main`; D13-F1, DEC-189 C1–C3): it is the one floating element above the dock and stays. What C3 forbids is a second floating element beside it. The bottom banners — passkey offer (`.pp`), install offer (`.ip`), cookie notice (`.cc`) — ran the full width at z-index 38–40 under the FAB's 40, so the FAB lay over the banner's right end (measured on `/me/feed` at 390 px with a banner mounted: FAB 318–374, banner 12–378). Fixed: while a FAB is on the page the banner takes the room to its left (12–306), and while the fan is open the banners are not drawn (C3). Not changed: `.fn-toast`, transient and centred, which can still touch the FAB's corner on a long sentence.
- **Allowed in the guard of layer 4:** `FlowDock` and the FAB (`.ff-fab`, `.ff-fan`) under `MainLayout`; sheets/scrims, toasts and banners are layers above the dock by C1 and are listed by name with that reason.

## Layer 4 — the guard

`BottomFixedElementGuardTests` (tests/Architecture, #9340): every selector that is `position: fixed` and has a `bottom` offset anywhere in the web project's CSS must be on its allowlist with a kind — the dock, the FAB and its fan, a sheet/panel (a layer above the dock, C1), a banner or toast, a page that is not under `MainLayout` (checked against the page's own `@layout`), the auth shell's dock. Fixed and bottom are paired per file and per selector, not per rule, because `.ff-fab` says them in two rules. An entry whose selector no longer matches fails the build, so the list can only shrink. A new bar of a page's own fails with the instruction to put its keys in `ShellDockState`. Not covered: full-viewport scrims (no bottom edge) and `sticky` (a bar inside a panel's own scroll).

## Left, by the owner's ruling of 02.11 (a layer of its own, after the boards are approved)

`/me/feedback` and the profile gallery (`/practitioner/media-library`) still draw the dock's «Закрити · Зберегти» on the desktop: a glass panel on the right (D52-L2) with the keys at its foot. Boards `DeskFeedbackForm`, `DeskFeedbackSent` and the gallery's panel in the profile edit mode do not exist yet.

## Layer 5 — «Назад» leaves the panel bar

Owner remark 03.11: if the actions are buttons of the panel, the drill-in «Назад» in its old shape is no longer current. The boards agree: the bars of `TabletSplit` («Пауза · Змінити · Відмітити всіх»), `DeskActual` («Усі прийшли · Готово») and `DeskActionClassPlace` («Закрити · Зберегти») carry only the surface's actions. `DockKey.Exit` (27 call sites) is the dock's way back to a list a phone hides behind the detail; from 768 px the list stands beside the panel. The factory now carries `DockRoles.Exit`, and `FlowPanelActions` does not draw that key. A detail whose only key is the exit keeps an empty bar in the page, hidden (`fpa--none`), because the bar's presence is what keeps the contextual dock from drawing «Назад» at the bottom of the screen. The wizard's «Назад» (a step back, `DeskWizard`) and a confirmation step's «Назад» (`DockRoles.Back`) are not the exit key and stay.
