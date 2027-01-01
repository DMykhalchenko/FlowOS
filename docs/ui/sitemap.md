# FlowOS Sitemap

Trace ID: TRC-UI-PLAN-001

Authoritative map of the **routable UI surface** — generated from the actual `@page` / `@layout` directives and folder-level `_Imports.razor` in `src/Web/FlowOS.Web/Components/Pages/**`. When routes change, update this file in the same PR.

**This markdown is the only copy.** A rendered `sitemap.html` sat next to it until #5067 — a
hand-exported VS Code markdown preview, 36 MB, with nothing in the repo regenerating it. Two
commits in its whole life against five to this file, so it held whatever the markdown said on the
day someone last exported it and certified a retired answer from then on: it still called
`/practitioner/content` canon-documented and intentional on the authority of page-canon §5a — a
section that says the opposite — which is the false certification that made the #2311/#2315 orphan
audit pass over that route. This file's own row for it has since moved twice (#5013 retracted the
claim, then gave the route a real surface); the export moved neither time. **Do not export a new one.** GitHub renders this file; a second copy
with no generator is a second source of truth that only ever gets less true.

## How layout & auth are resolved

- **App default layout** is `MainLayout` (`Components/Routes.razor` → `AuthorizeRouteView DefaultLayout="typeof(MainLayout)"`). A page with no `@layout` and in a folder whose `_Imports.razor` sets none uses `MainLayout`.
- **Folder-level layout defaults** (`_Imports.razor`): `Pages/Admin/**` → `AdminDisciplineGateLayout`, `Pages/Practitioner/**` → `PractitionerGateLayout`, `Pages/Student/**` → `StudentMeLayout`. A page may override with its own `@layout`.
- **Auth default**: pages require authentication by default (root `_Imports.razor` `@attribute [Authorize]`). Public pages must declare `[AllowAnonymous]`. Some pages add a policy gate (e.g. `AuthorizationPolicies.StudioStaff`).
- 7 layouts exist: `MainLayout`, `AccountLayout`, `LandingLayout`, `EmbedLayout` (the booking widget's framed page only, #7250), `StudentMeLayout`, `PractitionerGateLayout`, `AdminDisciplineGateLayout` (`Components/Layout/*.razor`).

**138 routes in 129 page files** (recounted 2026-10-03 in #6927 — the figure had drifted 79 → 86 → 138, because nothing compared this file to the code). A route is one `@page` directive in `src/Web/FlowOS.Web/Components/**`; seven files declare more than one (`LegalDocumentPage` four, six others two — a create/edit pair), which is why routes outnumber files. The count is reproduced with `grep -rhE '^\s*@page\s' src/Web/FlowOS.Web/Components --include=*.razor | wc -l`, and `SitemapDocCoverageGuardTests` fails the build when a route is routable but missing from a table below, or listed below but not routable (see *Notes on completeness* for what it does not check). `auth` column: `anon` = `[AllowAnonymous]`, `auth` = authenticated (default), `staff` = `StudioStaff` policy, `platform-admin` = `PlatformAdmin` policy.

**`Kind` column** (added #2321, after finding pages built before the feed-projection model existed and never adapted/retired when it landed — page-canon §6 "route → flow collapse"): a route's classification, so drift between "what this route is" and "what canon says it should be" is visible at a glance instead of buried in prose. Controlled vocabulary:

| Kind | Meaning |
|---|---|
| `page` | A standalone rendering page — the default; unmarked rows below are `page` unless another value is verified and noted. |
| `dock` | One of the shell's 3 fixed nav-dock keys — Актуальне · Меню · Календар (#6944; «Меню» raises the launcher sheet and is no destination) — or their per-facet resolution. |
| `redirect` | A deep-link-fallback that renders nothing and immediately navigates elsewhere (#1890/#2312/#2321 pattern) — verify the actual redirect target in code, not just that a route "looks like" a fallback. |
| `drill-in` | Reachable only from inside another surface (a picker, a list-row action, a nested create-menu) — not itself a nav target. |
| `assist` | Reached via a feed's empty-state/end-of-feed assist card (`RoleBasedFeedAssistProvider`), not a nav item. |
| `feed-target` | Still a standalone page today, but page-canon has ratified dissolution into a Стрічка feed group — tracked by issue number until it ships. |
| `settings-target` | Still a standalone page today, but ratified to fold into a Settings-ring category — tracked by issue number. |
| `profile-target` | Still a standalone page today, but ratified to fold into Profile's own edit-form drum — tracked by issue number. |
| `linked-target` | Stays a dedicated page (not dissolving anywhere) but is ratified to gain a documented in-app link from elsewhere, since it currently has none — tracked by issue number. |
| `admin-op` | A sanctioned `/platform/*` operational-management screen — `PlatformAdmin` authorization has no ring to project into, so these stay dedicated routes (page-canon §6, *Platform* section below). **Not** the old `/admin/*` studio carve-out: page-canon §6 retired that one (#2473) and every former `/admin/*` list route now redirects into a feed cell — see the *Admin / studio* section below. |

## Public / unauthenticated

| Route | Page | Kind | Layout | Auth |
|---|---|---|---|---|
| `/` | `Home.razor` | `page` | LandingLayout | anon |
| `/practitioners` | `Public/PractitionerDirectoryPage.razor` | `page` | LandingLayout | anon |
| `/classes` | `Public/ClassCataloguePage.razor` (the head; the page is the library's `Public/ClassesView.razor`, which the app draws too, #13990) | `page` | LandingLayout | anon — the class catalogue's index (#9976); behind the default-off `Release.Classes.Catalogue` (404 while off); 404 until a page exists, `noindex, follow` while Thin, in the sitemap only when Indexable |
| `/classes/{City}` | `Public/ClassCataloguePage.razor` | `page` | LandingLayout | anon — a city's groups and nearest classes; `{City}` is a slug of `config/catalogues/cities.json`, a Thin city is `noindex, follow` |
| `/classes/{City}/{Group}` | `Public/ClassCataloguePage.razor` | `page` | LandingLayout | anon — one discipline group in a city, or `online` for `{City}`; the class list by day; filters are query strings, never in the sitemap. With `Release.Landing.ClassDoors` a direction key is a page too (D51-L11): the classes of all its groups, answering 200 with an empty state when there are none |
| `/classes/{City}/{Group}/{District}` | `Public/ClassCataloguePage.razor` | `page` | LandingLayout | anon — one discipline group in one district of a city (#10317, boards `ClassCatalogueDistrict`, `DeskClassCatalogueDistrict`); a district of the city's list only, never `online`; same thresholds as the group page |
| `/p/{Slug}` | `Public/PractitionerPublicProfilePage.razor` | `page` | LandingLayout | anon |
| `/шукаю` | `Public/SeekFormPage.razor` | `page` | LandingLayout | anon — the general «Шукаю» form, no space and no teacher (D52-X63p, #12147): discipline, format, city and district; dark behind `Release.Relationships.Seek`; not in `/sitemap.xml` |
| `/попит` | `Public/DemandPublicPage.razor` | `page` | LandingLayout | anon — the public «Попит» (D52-X63, #12147): cities with groups of three open requests and more, no names; a signed-in person with a city is sent there; dark behind `Release.Relationships.Seek`; in `/sitemap.xml` while some city has a group, `noindex` otherwise |
| `/попит/{City}` | `Public/DemandPublicPage.razor` | `page` | LandingLayout | anon — a city of «Попит» (or «онлайн»); an unknown city is a 404, a city without a group is `noindex`; dark behind `Release.Relationships.Seek` |
| `/шукають-викладачів` | `Public/SpaceSeekPublicPage.razor` | `page` | LandingLayout | anon — «Простори шукають викладачів» (D52-X63c, #12156): the open requests of spaces with the space's name, never a person; `?city=` and `?d=` filter; «Відгукнутися» leads a teacher to `/me/notifications` and anyone else to `/activate`; dark behind `Release.Relationships.SeekTeacher`, `noindex` while empty; not in `/sitemap.xml` |
| `/шукають-зал` | `Public/HallDemandPublicPage.razor` | `page` | LandingLayout | anon — «Шукають зал» (D52-X63b, #12320): the open hall requests of teachers WITHOUT names; `?city=` and `?district=` filter; «Запропонувати зал» leads an owner to `/me/feed?group=studio&view=halls` and anyone else to `/activate`; dark behind `Release.Leasing.SeekHall`, `noindex` while empty; not in `/sitemap.xml` |
| `/p/{Slug}/шукаю` | `Public/SeekFormPage.razor` | `page` | LandingLayout | anon — «Шукаю» from a teacher's link, the teacher is the addressee (D52-X63, #12147); dark behind `Release.Relationships.Seek`; not in `/sitemap.xml` |
| `/p/{ActorSlug}/pages/{PageSlug}` | `Public/PlatformContentPublicPage.razor` | `drill-in` | LandingLayout | anon |
| `/pages/{TenantSlug}/{Slug}` | `Public/PublicContentPage.razor` | `drill-in` | LandingLayout | anon |
| `/s/{Slug}` | `Public/StudioPublicHomePage.razor` (the head; the page is the library's `Public/SpaceView.razor`, which the app draws too, #13999) | `page` | LandingLayout | anon |
| `/s/{Slug}/classes` | `Public/StudioClassesPage.razor` | `page` | LandingLayout | anon |
| `/s/{Slug}/book/{SlotId:guid}` | `Public/BookingPage.razor` | `drill-in` | LandingLayout | **auth** |
| `/bring-flowos` | `Public/ConversionFormPage.razor` | `page` | LandingLayout | anon |
| `/privacy` · `/terms` · `/offer` · `/refund-policy` | `Public/LegalDocumentPage.razor` | `page` | LandingLayout | anon |
| `/partners` | `Public/PartnersPage.razor` | `page` | LandingLayout | anon — the partner role's terms, Ukrainian only (#12823, boards `PartnersPhone`, `Partners`) |
| `/pricing` | `Public/PricingPage.razor` | `page` | LandingLayout | anon |
| `/contacts` | `Public/ContactsPage.razor` | `page` | LandingLayout | anon |
| `/help` | `Public/HelpIndexPage.razor` | `page` | ReadingLayout | anon — the help centre's list (D52-H3, #9893); no site header or footer, the page draws its own list column |
| `/guides` | `Public/GuidesPage.razor` | `page` | ReadingLayout | anon — the guides' list (#10319, boards `Guides`, `DeskGuides`); 404 while no guide is published |
| `/guides/{Slug}` | `Public/GuidePage.razor` | `page` | ReadingLayout | anon — one guide, from `docs/guides/<slug>.md` (`status: published`); a draft or an unknown slug is a 404; Article, BreadcrumbList and FAQPage markup, a live «Найближчі заняття» block |
| `/help/{Slug}` | `Public/HelpArticlePage.razor` | `page` | ReadingLayout | anon — one article, from `docs/help/articles/<slug>.md`; an unknown slug shows «Такої статті немає» |
| `/feedback` | `Public/FeedbackPage.razor` | `page` | LandingLayout | anon — the anonymous door; the signed-in one is `/me/feedback` |
| `/data-deletion` | `Public/DataDeletionPage.razor` | `page` | LandingLayout | anon |
| `/s/{Slug}/shop` | `Public/StudioShopPage.razor` | `page` | LandingLayout | anon |
| `/s/{Slug}/buy/{PlanId:guid}` | `Public/MembershipPurchasePage.razor` (what one buys for oneself is the library's `Shared/PlanOfferView.razor`, a gift is `Shared/PlanGiftOffer.razor` and `Shared/PlanGiftState.razor`; the app draws them too, #14003, #14033) | `drill-in` | LandingLayout | anon — deliberately not in `/sitemap.xml` (page-canon §6) |
| `/p/{Slug}/buy/{PlanId:guid}` | `Public/TeacherGiftBuyPage.razor` | `drill-in` | ReadingLayout | anon — a gift of a teacher's plan (#12603); not in `/sitemap.xml` |
| `/s/{Slug}/шукаю` | `Public/SeekFormPage.razor` | `page` | LandingLayout | anon — «Шукаю» from a space's link (D52-X63, #12147): the chips, then the phone only at «Надіслати запит»; dark behind `Release.Relationships.Seek`; not in `/sitemap.xml` |
| `/embed/s/{Slug}` | `Embed/BookingWidgetPage.razor` | `drill-in` | EmbedLayout | anon — the booking widget's framed page, shown inside a studio's own site (ADR-0024, #7250); dark behind `Release.Booking.EmbedWidget`; not in `/sitemap.xml` |
| `/b/{Token}` | `Public/BookingLinkPage.razor` | `drill-in` | LandingLayout | anon — a guest's personal booking link (BookingLink board, #9046): shows the booking, the calendar and a one-tap cancel; the token is a bearer secret, noindex, `robots.txt` disallows `/b/` |
| `/gift/{Code}` | `Public/GiftRedeemPage.razor` | `drill-in` | ReadingLayout | anon — the activation of a gift membership (boards GiftRedeem*, #11551); the code is a bearer secret, noindex, no analytics, `robots.txt` disallows `/gift/`. Spec: `docs/ui/pages/gift/[Code]/spec.md` |
| `/m/{Code}` | `Public/MembershipJoinPage.razor` | `drill-in` | ReadingLayout | anon — joining a shared membership by its link (boards MembershipJoin, DeskMembershipJoin, DEC-451, #13667); the code is a bearer secret, noindex, no analytics, `robots.txt` disallows `/m/`; dark behind `Release.Memberships.Shared` |
| `/events/{SlotId:guid}/book` | `Public/VenuelessBookingPage.razor` | `drill-in` | LandingLayout | anon — the venue-less counterpart of `/s/{Slug}/book/{SlotId}` (#6523) |

> This table is the **route surface**; it is not the same list as what `/sitemap.xml` advertises, and
> conflating the two is how four of these routes stayed out of search (#3726). Which routes are
> advertised, and under which predicate, is ratified in `page-canon.md` §6.

> The public funnel is served on `LandingLayout` (page-canon §130/§137); a guard
> (`PublicFunnelLandingLayoutGuardTests`) keeps `/p` · `/s` · `/pages` off the authenticated
> `MainLayout`. Auth stance: browsing (`/p`, `/s/.../classes`, `/pages/…`) is anonymous; **booking**
> (`/s/.../book/...`) is `[Authorize]` — the conversion point — and the sign-in `ReturnUrl` round-trips
> back to the booking after login.

## Account / auth — `AccountLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/account/sign-in` | `Account/SignInPage.razor` | `page` | anon |
| `/account/register` | `Account/RegisterPage.razor` | `redirect` | anon (redirects to the sign-in door) |
| `/account/forgot-password` | `Account/ForgotPasswordPage.razor` | `page` | anon |
| `/account/reset-password` | `Account/ResetPasswordPage.razor` | `page` | anon |
| `/account/verify-email` | `Account/VerifyEmailPage.razor` | `page` | anon |
| `/invite/{Token}` | `Account/InvitePage.razor` | `page` | anon — the page behind an invitation link, three token kinds and four reasons (#7528). Spec: `docs/ui/pages/account/invite/spec.md` |
| `/account/phone-claim` | `Account/PhoneClaimPage.razor` | `page` | anon — the two links of the phone-claim letter (DEC-365, #7378); the token is the credential, nothing changes on GET. Spec: `docs/ui/pages/account/phone-claim/spec.md` |
| `/account/complete-facebook-signup-form` | `Account/CompleteFacebookSignupPage.razor` | `page` | anon |
| `/account/complete-phone-signup-form` | `Account/CompletePhoneSignupPage.razor` | `page` | anon — the phone-registration counterpart of the Facebook completion form below |
| `/account/telegram-signin/waiting` | `Account/TelegramSignInWaitingPage.razor` | `page` | anon — the landing `TelegramSignInEndpoints` redirects to while the bot handshake completes; no in-app link by design |
| `/account/settings` | `Settings/LegacySettingsRoutes.razor` | `redirect` | auth — redirect into the unified `/settings` tree (#8355; it answered 404 before). Reads the student id map; every other query parameter rides along. |
| `/account/settings/security` | `Account/SecuritySettingsPage.razor` | `redirect` | auth (default layout) — deep-link fallback (#1890), redirects to `/settings?active=security` (#8355; it went through `/me/settings` before) forwarding its query string (OAuth link/unlink status banner) |
| `/account/tenant-unavailable` | `Account/TenantUnavailablePage.razor` | `page` | anon (middleware redirect) |
| `/activate` | `Account/ActivateFacetPage.razor` | `page` | auth |

## Errors — `AccountLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/error/404` | `Errors/NotFoundPage.razor` | `page` | anon |
| `/error/403` | `Errors/ForbiddenPage.razor` | `page` | anon |
| `/error/500` | `Errors/ServerErrorPage.razor` | `page` | anon |

## Onboarding — `AccountLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/onboarding/host` | `Onboarding/HostOnboardingPage.razor` | `page` | auth |

## Top-level authenticated — `MainLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/calendar` | `CalendarPage.razor` | `dock` | auth — the real Календар destination for every facet (`FlowDock.razor`'s Календар key is hardcoded here, no per-facet branching — confirmed #2321) |
| `/apps/consent` | `DeveloperPlatform/ConsentPage.razor` | `page` | auth, `ConsentLayout` — where an owner or administrator of a space allows a third-party app to read it (ADR-0028, #12887), reached only from the app's own link; dark behind `Release.DeveloperPlatform.AppConsent` |
| `/developer`, `/developer/apps/{AppId:guid}` | `DeveloperPlatform/DeveloperPage.razor` | `page` | auth — the developer console: register, apps, addresses, keys, versions, visibility, complaints (ADR-0028, #13019); dark behind `Release.DeveloperPlatform.Console` |
| `/discover` | `DiscoverPage.razor` | `redirect` | any session — a pure redirect shim to `/practitioners` (#8449, owner 2026-10-24; it was `/me/feed?group=discover` until the student's Discover group was removed); the guard-tested (`FeedAssistRoutingGuardTests`) indirection every assist card/CTA links through. Not an orphan — verified in #2311 |
| `/me/notifications` | `Notifications/NotificationsPage.razor` | `page` | auth — the bell icon's target (`MainLayout.razor`'s top-bar), a personal `RecipientRef`-filtered inbox (#1964), distinct from the tenant-wide `/admin/notifications` queue. Lives under `/me/` in the URL and in `docs/ui/pages/` (path-based grouping) but is **not** a `StudentMeLayout` page — no facet chrome, MainLayout only, same as `/calendar`/`/discover` above (#2419-adjacent audit, 2026-07-11 — previously undocumented) |
| `/me/messages` | `Notifications/MessagesPage.razor` | `page` | auth — the envelope key's target (DEC-389, #9140): the conversation list, and one conversation beside it from 768 px (was the «Повідомлення» tab of «Вхідні») |
| `/me/messages/c/{ConversationId:guid}` | `Notifications/MessagesPage.razor` | `page` | auth — one conversation, the same page as `/me/messages` with the thread open: beside the list from 768 px, over it below |
| `/me/messages/c/new` | `Notifications/MessagesPage.razor` | `page` | auth — a conversation that does not exist yet, started from a client's card (`?with={personId}&as={spaceId}`, #7450 slice 3): the same page, an empty stream and the field focused |
| `/me/notifications/c/{ConversationId:guid}` | `Notifications/LegacyConversationRedirect.razor` | `page` | auth — redirect to `/me/messages/c/{id}` (DEC-389): a link in a letter, a push or a messenger keeps working |
| `/me/notifications/c/new` | `Notifications/LegacyConversationRedirect.razor` | `page` | auth — redirect to `/me/messages/c/new`, the query kept (DEC-389) |
| `/me/feedback` | `Feedback/MeFeedbackPage.razor` | `page` | auth — the signed-in feedback form (#5404), reached from `FlowAccountMenu`; the anonymous one is `/feedback`. Lives under `/me/` but is **not** a `StudentMeLayout` page, same as `/me/notifications` |
| `/me/whats-new` | `WhatsNew/WhatsNewPage.razor` | `page` | auth — the release changelog list (#6974), filterable by audience (`?for=`); destination of the in-app release notification (#6976). Reads the changelog files embedded in the image. Lives under `/me/` but is **not** a `StudentMeLayout` page, same as `/me/notifications` |
| `/me/account` | `Account/AccountPage.razor` | `page` | auth — «Акаунт», where the header avatar leads (D46-N2, DEC-349, #7655): «Мій публічний профіль →», theme and language, notifications, security, settings, «Що нового», the gated «Розблокувати Pro» and platform door, and Вийти. Holds what the avatar's popover held; the name, photo and gated rows come from `MainLayout` as a cascading `AccountSurface`. Spec: `docs/ui/pages/me/account/spec.md`. |

> **Built — the unified settings tree `/settings` (epic #6941, spec `pages/settings/spec.md`, #6951).** One route with four owner-boundary sections (Акаунт · Учень · Викладач · Простір), superseding the three per-facet rings below, which are now `redirect` rows. Categories that later children of the epic add or remove (the «Люди» move, the catalogs, the security accordion) change the tree, not the routes.

## Student / client — `/me/*` · `StudentMeLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/me/feed` | `Student/FeedPage.razor` | `dock` | auth |
| `/me/bookings` | `Student/MyBookingsPage.razor` | `redirect` | auth — → `/me/feed`; folded into «Актуальне» (#2903). Was recorded here as `page` |
| `/me/membership` | `Student/MyMembershipPage.razor` | `redirect` | auth — → `/me/profile`; a fact-row on the profile (#2903). Was recorded here as `page` |
| `/me/history` | `Student/MyHistoryPage.razor` | `redirect` | auth — → `/me/feed`; the scroll-back of «Актуальне» (#2903). Was recorded here as `page` |
| `/settings` | `Settings/SettingsPage.razor` | `page` | `MainLayout` / auth — the ONE settings surface (#6951, spec `pages/settings/spec.md`): Акаунт · Учень · Викладач · Простір, the visible sections decided by the ACTIVE facet; hosts the three hard gates (account key → «Безпека», new-account name → «Профіль» `?gate=new-account`, disciplines → the facet's own «Дисципліни»). |
| `/settings/poster` | `Settings/PosterPage.razor` | `page` | `MainLayout` / `StudioStaff` — the owner's A5 poster (#7632, D52-X54, DEC-340 item 4; boards Poster, DeskPoster, PosterSheet): the sheet's preview, where the code leads (`/s/{slug}?utm_source=qr&utm_medium=flowos`), «Друкувати» → the browser's print, `@page A5` (`css/poster-print.css`). Entered from «Поділитися й вбудувати» (#7634). |
| `/me/settings` | `Settings/LegacySettingsRoutes.razor` | `redirect` | auth — redirect into the unified `/settings` tree (epic #6941, #6951; closes #1890). Translates the old `?active=` ids (S-rows of `pages/settings/spec.md` → «Старі `?active=` → нові») and carries every other query parameter. |
| `/me/settings/disciplines` | `Student/DisciplinesSettingsPage.razor` | `page` | auth (overrides to `MainLayout`) — «Дисципліни» of a student, a page of the menu «Навчання» (D52-X102, #12978; boards MyDisciplines, DeskMyDisciplines): its own head and the body of the settings category; a student has no first-run gate (#6959). It was a redirect to `/settings?active=disciplines` (#6951). |
| `/me/event/{SlotId:guid}` | `Student/EventDetailPage.razor` | `drill-in` | auth |
| `/me/settings/profile` | `Student/NewAccountProfilePage.razor` | `redirect` | auth (overrides to `MainLayout`) — redirects to `/settings?active=profile`, carrying `gate=new-account` and every other parameter (`error`, `fos_evt`, …): the new-account name gate (DEC-121 (its SMS-only ruling 2 is DEC-122's)/#5236) is the «Профіль» category now (#6951). |
| `/me/close/{OccurrenceId:guid}` | `Student/TrustReflectionPage.razor` | `drill-in` | auth — the trust-reflection screen; reached from the pending-reflection feed row, `CalendarPage` and the class-closed notification (`ClassClosedNotificationAdapter`) |
| `/me/reflection/{OccurrenceId:guid}` | `Student/ReflectionRedirectPage.razor` | `redirect` | auth — → `/me/close/{OccurrenceId}`. Was recorded here against `TrustReflectionPage` as a `drill-in`; the page moved to `/me/close` and this route became the shim |

## Practitioner — `/practitioner/*` · `PractitionerGateLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/practitioner/profile` | `Practitioner/PractitionerProfilePage.razor` (shared `Shared/Profile.razor`, own-mode) | `page` | auth — reached from the header account menu's «Профіль» item (§5a, #6944); it was a dock destination until the dock became Актуальне · Меню · Календар |
| `/me/profile` | `Student/StudentProfilePage.razor` (shared `Shared/Profile.razor`, student variant) | `page` | auth — the student's «Профіль» account-menu target (#6944); the membership fact-row (#2903) lives here |
| `/practitioner/schedule` | `Practitioner/SchedulePage.razor` | `page` | auth — **ratified, kept distinct (#2321 → #2329)**: shows every booking-open session at every collaborating studio regardless of instructor — a third distinct dataset not covered by `/calendar` or `#2322`'s «Простори». An earlier pass planned to retire this as a `/calendar` redirect; caught and reverted before shipping (would have silently dropped data). Stays its own dedicated route, canon-fixed (`FlowCalendar`/`Segment`, real studio names, retry handling) |
| `/practitioner/spaces` | `Practitioner/SpacesPage.razor` | `redirect` | auth — **resolved live (#2322)**: retired as a deep-link fallback to `/me/feed?group=spaces`, the new «Простори» feed group (each unclaimed open slot across active collaborations, «Зайняти» as its next-move action) |
| `/practitioner/find-space` | `Practitioner/FindSpacePage.razor` | `assist` | auth — reached via the ring's own empty-state assist card (`RoleBasedFeedAssistProvider`, canon's "empty feed offers a relevant action"), not a nav item |
| `/practitioner/find-hall` | `Practitioner/FindHallPage.razor` | `page` | auth — a person with a practitioner profile; reached from the «Знайти зал» tile of the launcher sheet (Викладання), spec `pages/me/find-hall/spec.md` (#7361) |
| `/practitioner/trust` | `Practitioner/TrustLedgerPage.razor` | `redirect` | auth — **resolved (#6948, reversing #2323)**: a permanent redirect to `/me/feed?group=trust`, the private «Довіра» cell of the Teacher ring (owner-only, direction words only — `pages/me/feed/spec.md` → «Довіра»). It redirected to `/practitioner/settings?active=trust` from #2323 until the settings tree dropped the category (epic #6941) |
| `/practitioner/demand` | `Practitioner/TeacherDemandPage.razor` | `linked` | auth (Practitioner), dark behind `Release.Relationships.Seek` — «Усе про викладання» → «Попит поруч» (D52-X63e, #12375): the groups students look for nearby and the teacher's own «Шукаю» form to share |
| `/practitioner/collaborations` | `Practitioner/CollaborationsPage.razor` | `linked` | auth — **resolved live (#2325)**: an invite raises a `NotificationRequest` (`Email` channel, new `"actor:<guid>"` `RecipientRef` scheme — pending delivery until #1967 ships an Email dispatcher, see `page-canon.md`) to alert the invited practitioner; the route itself stays (not folded into the feed — pause/resume/end/vouching management is ongoing relationship work, not a time-relevant feed item) and is now a documented link from the practitioner Settings ring's «Роль і студії» category (`RolesSettingsBody`, `_hasTeacher`-gated) |
| `/practitioner/collaborations/new` | `Practitioner/InviteCollaborationPage.razor` | `redirect` | auth — → `/me/feed?group=practitioners`, the studio's «Практики» cell, where the invite now happens inline (#2543/#2552). Was recorded here as a `drill-in` reachable from `/practitioner/collaborations`; that link now points straight at the cell |
| `/practitioner/events/{SlotId:guid}/edit` | `Practitioner/EditVenuelessEventPage.razor` | `drill-in` | `Practitioner` policy — reached from `EventDetail` |
| `/practitioner/host-leases` | `Practitioner/HostLeasesPage.razor` | `redirect` | auth — → `/me/feed?group=studio-relations&view=leases`, the «Оренда приміщень» sub-view of «Студії» (#5953, #6296) |
| `/practitioner/host-leases/new` | `Practitioner/ProposeHostLeasePage.razor` | `drill-in` | auth — reached from the feed (`FeedPage`) |
| `/practitioner/instructors` | `Practitioner/InstructorsPage.razor` | `page` | auth — the roster of studio-owned instructors a practitioner created (#3335); parent of `/practitioner/instructors/new` |
| `/practitioner/instructors/{LeaderId:guid}` | `Practitioner/InstructorsPage.razor` | `drill-in` | auth — the page of one leader of the space (#13737, D52-K31): schedule, classes led, public page, contacts; from 768 px the panel beside the list; a leader of another space is «not found» |
| `/practitioner/rent-charges` | `Practitioner/RentChargesPage.razor` | `drill-in` | auth — reached from `FeedPage` (`docs/ui/pages/practitioner/rent-charges/spec.md`) |
| `/practitioner/learning-paths` | `Practitioner/LearningPaths/TeacherLearningPathsPage.razor` | `page` | a teacher's own plans, the body of the settings category as a page of its own (D52-N17, #10622); the old `/settings?active=learning-paths` leaves for it |
| `/me/teachers` | `Student/MyTeachersPage.razor` | `page` | «Мої викладачі» of a student, the body of the settings category as a page of its own (D52-N17, #10622); the old `/settings?active=student-people` leaves for it, query and all; spec [`pages/me/teachers`](pages/me/teachers/spec.md) |
| `/me/payments` | `Student/MyPaymentsPage.razor` | `page` | «Мої оплати» of a student (#11061, owner 20.11; boards MyPayments, DeskMyPayments): what they paid in every space and to teachers, a debt first, by month, the sheet of one payment; no release flag (owner 20.11) |
| `/me/requests` | `Student/MySeekRequestsPage.razor` | `page` | «Мої запити» of a student (D52-X63, X63a; #12147; boards MySeekRequests, MySeekRequestSheet; entry MenuPlacesStudentAllSeek): their own «Шукаю» requests, «Діють» and «Завершені», the sheet with «Подовжити на 30 днів» and «Скасувати запит»; dark behind `Release.Relationships.Seek` (off: the address goes to the feed) |
| `/me/plans` | `Student/MyPlansPage.razor` | `page` | «Мої плани» of a student (D52-X44, #11633, owner 28.11; boards MyPlans, MyPlansEmpty, DeskMyPlans, DeskMyPlansEmpty): the plans they hold with their progress (steps, levels or hours), the finished ones under «Завершені · N», one line when there are none; the tiles «Мої плани · N» and «Ще N ›» of «Меню → Навчання» lead here; a row opens the plan's sheet in the cell «Навчання» (`?item=`), in the app over the list (`?plan=`, #13921); no release flag; `[Authorize]`. |
| `/me/memberships` | `Student/MyMembershipsPage.razor` | `page` | «Мої абонементи» of a student (D52-X44, #11629, owner 27.11; boards MyMemberships, MyMembershipsEmpty, DeskMyMemberships, DeskMyMembershipsEmpty): every membership they hold in every space — «Діють» (what is left, till when, «закінчується» in red; a membership not begun or paused stands here too), then «Завершені»; state 0; the chip «Мої абонементи» of «Меню → Навчання» leads here; a row opens nothing yet (the detail is the next layer); no release flag; `[Authorize]`. |
| `/practitioner/learning-paths/new` · `/practitioner/learning-paths/{Id:guid}` | `Practitioner/LearningPaths/PractitionerLearningPathPage.razor` | `drill-in` | `Practitioner` policy — a teacher's own plan (DEC-146, #6305); the studio twin is `/admin/learning-paths/*`. Route base is built in `LearningPathEditor`/`LearningPathDetail`, so a literal grep does not find the door |
| `/practitioner/overview` | `Practitioner/TeacherOverviewPage.razor` | `page` | `Practitioner` policy — «Огляд» of a teacher (board `OverviewTeacher`, #7468 layer 2): the same numbers over every class the teacher leads, «Де ви ведете», «Запити на заняття»; reached by its address until a `MenuPlacesTeach` board draws the row |
| `/practitioner/students` | `Practitioner/TeacherStudentsPage.razor` | `drill-in` | `Practitioner` policy — «Мої учні» of the teacher: segments Ходять · Нові · Зникли, the list, «Підписники» (D27-T1, #8762); reached by its address until the `MenuPlacesTeach` board draws the tile |
| `/practitioner/packages` | `Practitioner/TeacherPackagesPage.razor` | `drill-in` | `Practitioner` policy — «Мої абонементи» of a teacher with no space (boards `TeacherPackages` / `DeskTeacherPackages`, DEC-417, #12666): the kinds with terms, price and sale state; the menu tile awaits the owner's place for it |
| `/practitioner/packages/new` | `Practitioner/TeacherPlanFormPage.razor` | `drill-in` | `Practitioner` policy — a new plan of the teacher (board `PlanNew`, #12666) |
| `/practitioner/packages/{PlanId:guid}/edit` | `Practitioner/TeacherPlanFormPage.razor` | `drill-in` | `Practitioner` policy — edit one of the teacher's own plans, with «Стан» (#12666) |
| `/practitioner/students/{PersonId:guid}` | `Practitioner/TeacherStudentCardPage.razor` | `drill-in` | `Practitioner` policy — the card of one of the teacher's students (board `MyStudentCard`, #9279): «Написати», «Подзвонити» (a disclosed phone, audited), «Відвідування», «Наступне», «Навчання»; reached from a row of «Мої учні» |
| `/practitioner/students/invite` | `Practitioner/InviteStudentPage.razor` | `redirect` | `Practitioner` policy — redirects to `/practitioner/students?add=true` (the shared «Додати учня» sheet, #9445) |
| `/practitioner/instructors/new` | `Practitioner/CreateStudioInstructorPage.razor` | `drill-in` | auth — drill-in from `/practitioner/venues` (`VenuesPage.razor`), itself a canon-sanctioned drill-in |
| `/practitioner/media-library` | `Practitioner/MediaLibraryPage.razor` | `redirect` | auth — **resolved live (#2324)**: retired as a deep-link fallback to `/practitioner/profile/edit?active=gallery`, the new «Галерея» category in Profile's own §4a edit-form drum (`ProfileGalleryEditBody`) |
| `/practitioner/profile/edit` | `Practitioner/EditProfilePage.razor` | `edit-target` | auth — own-mode only, the Profile §4a edit-form drum (#2324 ships its Галерея category; Фото/Основне/Дисципліни remain unbuilt — avatar already has inline hero editing, Дисципліни already lives in `/practitioner/settings`). Reached from Profile's own-mode gallery section, not a nav-dock addition |
| `/practitioner/settings` | `Settings/LegacySettingsRoutes.razor` | `redirect` | auth — redirect into the unified `/settings` tree (#6951); T-rows of `pages/settings/spec.md`. A first-load deep link here still opens on the Teacher facet (`MainLayout.ResolveFacetFromRoute`). |
| `/practitioner/settings/disciplines` | `Practitioner/DisciplinesSettingsPage.razor` | `redirect` | auth (overrides to `MainLayout`) — a deep-link fallback redirecting into `/settings?active=teach-disciplines` (#6951). |
| `/practitioner/settings/billing/plans` | `Practitioner/PractitionerPlansPage.razor` | `page` | auth (Teacher) — the teacher's own plans page (#11976): the body of `/admin/settings/billing/plans` (`PlanComparisonBody`) for `SubscriptionSubject.Practitioner` at the practitioner prices; reached from «Активувати Pro» of her «Підписка» and from her Pro-locked rows, not a nav item |
| `/practitioner/content` | `Practitioner/ContentHub/PractitionerContentHubPage.razor` | `page` | the teacher’s own pages, a page of its own from «Меню» (D52-N17, #10622); the old `/settings?active=pages` leads here |
| `/practitioner/content/new` | `Practitioner/ContentHub/CreatePlatformContentPage.razor` | `drill-in` | auth |
| `/practitioner/content/{Id:guid}` | `Practitioner/ContentHub/EditPlatformContentPage.razor` | `drill-in` | auth |
| `/practitioner/calendar` | `Practitioner/HostCalendarPage.razor` | `redirect` | auth — **corrected, was mislabeled here**: NOT the dock destination (`FlowDock.razor`'s Календар key is hardcoded to `/calendar` for every facet, no branching). Was a genuinely orphaned duplicate, missed by the #2311 audit; **resolved live (#2321)** as a deep-link fallback redirecting to `/calendar`, which already includes this page's data as a subset |
| `/practitioner/payments` | `Practitioner/PaymentsPage.razor` | `redirect` | auth — **resolved live (#2326)**: retired as a deep-link fallback to `/me/feed?group=payments`, the new «Оплати» feed group reusing `PaymentFeedItem`/`FlowCard` (already proven read-only in `Admin/Payments/PaymentListPage.razor`). Item next-move is Accept only — Refund was already dead/unreachable code in the retired page (its source, `GetPendingPaymentsForHost`, never returns an accepted/completed payment to refund) and is not carried over; «Записати» (Record) is a group-level trigger, not per-item |
| `/practitioner/venues` | `Practitioner/VenuesPage.razor` | `drill-in` | auth — canon-documented (page-canon.md: hall management "feeds the venue picker on session-create"), a sanctioned drill-in |
| `/practitioner/venues/new` | `Practitioner/CreateHallPage.razor` | `drill-in` | auth |
| `/practitioner/spaces/new` | `Onboarding/NewSpacePage.razor` (outside `Practitioner/` on purpose — #8552) | `drill-in` | auth — #7359, the «Новий простір» entry of the premises wizard (the address `/onboarding/host` hands a person without a studio here); spec: `practitioner/venues/spec.md` → Premises wizard |

> Per `page-canon.md` §6a, role-specific surfaces must appear as projections inside Стрічка/Календар, not
> as extra standalone routes/nav items. Audited per-route in #2311: `profile`, `content*`, `venues*`,
> `instructors/new`, and `find-space` are canon-sanctioned (dock destinations, documented drill-ins, or
> ring assist cards) — **not** violations. **`calendar` was wrongly recorded as canon-sanctioned here** —
> `FlowDock.razor`'s Календар key is hardcoded to `/calendar` for every facet with no per-facet branching,
> so `/practitioner/calendar` was never actually reachable from it; #2321 discovered and corrected this.
> `schedule`, `spaces`, `trust`, `collaborations*`, `media-library`, `payments`, and (newly discovered in
> #2321) `calendar` were genuinely orphaned/violating; **#2315/#2321 ratified a canon-first resolution for
> each** (see `page-canon.md` §6 "Practitioner orphan-route resolutions" for the full table), though
> `schedule`'s resolution was **ratified as kept distinct, not retired (#2329)** — an initial plan to retire
> it as a `/calendar` redirect was caught by code review and reverted before shipping: its query has no
> instructor filter at all and shows a third, genuinely distinct dataset (every booking-open session at
> every collaborating studio, any instructor) that neither `/calendar` nor `#2322`'s «Простори» covers, so
> it stays its own dedicated route (canon-fixed, not a duplicate). `calendar` **is resolved live** (#2321 —
> retires as a deep-link fallback to `/calendar`, verified as a strict subset of its aggregate; a real
> pre-existing bug in that aggregate's Host/Teacher-facet handling was also fixed in the same pass).
> `spaces` **is resolved live** (#2322 — retires as a deep-link fallback to `/me/feed?group=spaces`, the new
> «Простори» feed group). `trust` **is resolved** (#2323 folded it into settings; **#6948 reversed that** — it
> now retires as a permanent redirect to `/me/feed?group=trust`, the private «Довіра» cell). `clients` — DEC-097's studio-derived
> teacher↔client relationships — **ships directly as a settings category** (#4577, no orphaned route to
> retire: `GetClientRelationshipsForTeacherHandler`/`SetTeacherClientVisibilityHandler` had no caller at
> all until this task), the new «Клієнти» category (`ClientRelationshipsSettingsBody`, `/practitioner/settings?active=clients`)
> mirroring «Довіра»'s precedent — a private, self-only depth view with no dock, each row's visibility
> toggle saving itself inline (component-canon §6a). `media-library` **is resolved live**
> (#2324 — retires as a deep-link fallback to `/practitioner/profile/edit?active=gallery`, the new
> «Галерея» category in Profile's own §4a edit-form drum). `collaborations*` **is resolved live** (#2325 —
> stays a dedicated route (does **not** retire — pause/resume/end/vouching is ongoing relationship
> management, not a feed concern), gains an invite-created `NotificationRequest` trigger and a documented
> link from Settings' «Роль і студії» category). `payments` **is resolved live** (#2326 — retires as a
> deep-link fallback to `/me/feed?group=payments`, the new «Оплати» feed group; Refund excluded as
> pre-existing dead code, see the route table above).

## Admin / studio — `/admin/*` · `AdminDisciplineGateLayout` (unless noted)

**The `/admin/*` studio carve-out itself is RETIRED (page-canon §6, #2473).** Every one of the 13 former
management-list screens now redirects into a Стрічка feed group — the fold is complete in code, route
by route below. `admin-op` no longer applies to anything in this section; it survives only for the
genuinely distinct `/platform/*` carve-out (see below).

| Route | Page | Kind | Layout / Auth |
|---|---|---|---|
| `/admin` | `Admin/AdminIndexPage.razor` | redirect | → the host facet's home (`FacetRoutes.Home(AppFacet.Host)`, «Актуальне»). Bare `/admin` used to fall through to `/error/404` (#3652) |
| `/admin/practitioners` | `Admin/PractitionerBrowsePage.razor` | redirect | → `/me/feed?group=practitioners` — **folded into the «Викладачі» cell (#2543, epic #2473)** |
| `/admin/schedule` | `Admin/Schedule/ScheduleListPage.razor` | redirect | → `/me/feed?group=studio&view=all` — the «Усі» sub-view of «Розклад» (#6269; was the «Заняття» cell, #2532). `?group=slots` still resolves through the permanent alias |
| `/admin/schedule/new` | `Admin/Schedule/CreateSlotPage.razor` | `drill-in` | gate / auth |
| `/admin/schedule/{SlotId:guid}/edit` | `Admin/Schedule/CreateSlotPage.razor` | `drill-in` | gate / auth |
| `/admin/schedule/import` | `Scheduling/ImportSchedulePage.razor` | `drill-in` | gate / auth — a §4a **form** (batch create), not a list: see `pages/admin/schedule/import/spec.md`. Entry point is an assist row in the «Чернетки»/«Усі» sub-views of the «Розклад» feed cell (#6269; the «Заняття» cell until then). |
| `/admin/bookings` | `Admin/Bookings/BookingListPage.razor` | redirect | → `/me/feed` — **the «Бронювання» cell was removed on purpose (#8329); an old link must not answer 404 (#9575)** |
| `/admin/bookings/waitlist` | `Admin/Bookings/WaitlistPage.razor` | redirect | → `/me/feed` — **same (#8329, #9575)** |
| `/admin/bookings/new` | `Admin/Bookings/CreateBookingPage.razor` | `drill-in` | gate / auth |
| `/admin/analytics` | `Admin/Analytics/AnalyticsPage.razor` | `page` | `StudioStaff` policy — «Огляд» of a space (boards `Overview`, `OverviewEmpty`, `DeskOverview`; #7468): the period, four numbers with a comparison, the attendance by weeks, the fill of classes, «Попит»; entered from «Меню → Усе про простір → Огляд» and the sections row of a desktop |
| `/admin/demand` | `Admin/Demand/DemandPage.razor` | `page` | owner or administrator of the space (`GetSpaceDemandQuery`, `ISpaceAuthority`) — «Попит»: the two groups of demand, from 3 people, no names; «Створити» opens the event wizard (#7469); entered from «Усе про простір → Розклад» |
| `/admin/attendance` | `Admin/Attendance/AttendancePage.razor` | redirect | → `/calendar` — **retired, and NOT folded into a cell (#2527)**: it wrote the superseded `AttendanceRecord` model; attendance is marked on the class roster (ADR-0012's successor model). See `pages/admin/attendance/spec.md`. |
| `/admin/notifications` | `Admin/Notifications/NotificationsPage.razor` | redirect | → `/settings?active=space-notification-defaults` («Налаштування → Сповіщення учням») — **#9575** |
| `/admin/crm` | `Admin/Crm/ClientListPage.razor` | redirect | → `/me/feed?group=clients` — **folded into the «Клієнти» cell (#2540 shipped the cell, #2613 finished the fold — epic #2473)** |
| `/admin/crm/new` | `Admin/Crm/CreateClientPage.razor` | `redirect` | redirects to `/me/feed?group=clients&add=true` (the shared «Додати учня» sheet, #9445) |
| `/admin/crm/import` | `Admin/Crm/ImportClientsPage.razor` | `redirect` | redirects to `/me/feed?group=clients&import=true` (the «Імпорт учнів» sheet beside «Додати учня», #10255) |
| `/admin/crm/{ClientId:guid}` | `Admin/Crm/ClientDetailPage.razor` | `redirect` | gate / auth — **resolved (#2424)**: was a near-total duplicate of `/admin/crm`'s `?id=` inspector (FlowOS#1864's flagged alt-nav pair, confirmed still live in the 2026-07-11 audit, #2421). Had zero inbound links anywhere in the app. Now a thin redirect to `/admin/crm?id={ClientId}`, preserving any bookmark/deep-link |
| `/admin/memberships` | `Admin/Memberships/MembershipListPage.razor` | redirect | → `/me/feed?group=memberships` — **folded into the «Абонементи» cell (#2529, epic #2473)** |
| `/admin/memberships/plans` | `Admin/Memberships/MembershipPlansListPage.razor` | `redirect` | → `/settings?active=membership-plans` — «Простір → Абонементи», the plan catalogue (#6955, §6 rule C of epic #6941; reverses #6267, which had made it the «Види» sub-view of the «Абонементи» feed cell). `?group=membership-plans` and `?group=memberships&view=plans` land there too (the feed turns them into the same redirect). Issued memberships stay a feed cell. |
| `/admin/memberships/plans/new` | `Admin/Memberships/CreateMembershipPlanPage.razor` | `drill-in` | gate / auth |
| `/admin/memberships/plans/{PlanId:guid}/edit` | `Admin/Memberships/CreateMembershipPlanPage.razor` | `drill-in` | gate / auth |
| `/admin/memberships/new` | `Admin/Memberships/MembershipNewRedirectPage.razor` | redirect → the sheet «Новий абонемент» over `/me/feed?group=memberships` (#10946) | gate / auth |
| `/admin/memberships/{MembershipId:guid}/edit` | `Admin/Memberships/EditMembershipPage.razor` | `drill-in` | gate / auth |
| `/admin/payments` | `Admin/Payments/PaymentListPage.razor` | redirect | → `/me/feed?group=payments` — **folded into the «Оплати» cell (#2479, epic #2473)** |
| `/admin/payments/checkout` | `Admin/Payments/CheckoutRedirectPage.razor` | redirect | → `/me/feed?group=payments` — **the page «Нова оплата» became the sheet «Посилання на оплату» (#10670, owner 17.11); removal date 2027-02-18, after it the route may 404** |
| `/admin/gamification` | `Admin/Gamification/GamificationPage.razor` | redirect | → `/me/feed?group=achievements` — **⏸ the cell is hidden, waiting on #6274 (#6945): the redirect falls back to the default cell**; folded into the «Досягнення» cell (#2506, epic #2473)**. The ⚠ this row used to carry ("verify vs deprecated Щаблі/numeric-leaderboard decisions") is **resolved**: RES-007 removed the *trust* tiers, not client achievements, and this screen never rendered a leaderboard — see `pages/admin/gamification/spec.md`. |
| `/admin/shop/products` | `Admin/Shop/ProductListPage.razor` | redirect | → `/settings?active=shop` — **the product catalogue is the «Простір → Магазин» settings category (`ShopSettingsBody`, #6956, epic #6941)**, reversing the #2512 «Товари» feed-cell fold per §6 rule C (Pro-gate kept; orders stay a feed cell) |
| `/admin/shop/products/new` | `Admin/Shop/CreateProductPage.razor` | `drill-in` | gate / auth |
| `/admin/shop/products/{ProductId:guid}/edit` | `Admin/Shop/CreateProductPage.razor` | `drill-in` | gate / auth |
| `/admin/shop/orders` | `Admin/Shop/OrderListPage.razor` | redirect | → `/me/feed?group=orders` — **folded into the «Замовлення» cell (#2520, epic #2473)** |
| `/admin/shop/orders/new` | `Admin/Shop/PlaceOrderPage.razor` | `drill-in` | gate / auth |
| `/admin/content` | `Admin/Content/ContentHubPage.razor` | `page` | the pages of a space, a page of its own from «Меню» (D52-N17, #10622); the old `/settings?active=space-pages` leads here |
| `/admin/content/new` | `Admin/Content/CreateContentPage.razor` | `drill-in` | gate / auth |
| `/admin/content/{Id:guid}` | `Admin/Content/EditContentPage.razor` | `drill-in` | gate / auth |
| `/admin/apps` | `Admin/Apps/StudioAppsPage.razor` | `page` | the apps a space allowed in: what each may see, the events it did not get, revoke, report; the old `/settings?active=apps` leaves for it; behind `Release.DeveloperPlatform.StudioApps` (#13020) |
| `/admin/learning-paths` | `Admin/LearningPaths/LearningPathsPage.razor` | `page` | a space's plans, the body of the settings category as a page of its own (D52-N17, #10622); the old `/settings?active=space-learning-paths` leaves for it — **#9575** |
| `/admin/learning-paths/new` | `Admin/LearningPaths/CreateLearningPathPage.razor` | `drill-in` | gate / auth — reachable from Простір → Плани навчання студії (`?active=space-learning-paths`, #7034) create trigger, and lands on the new plan's own sheet `/admin/learning-paths/{id}` (#12528); no legacy list route to redirect (spec-first, #5241, epic #4900) |
| `/admin/learning-paths/{Id:guid}` | `Admin/LearningPaths/CreateLearningPathPage.razor` | `drill-in` | gate / auth |
| `/admin/settings` | `Settings/LegacySettingsRoutes.razor` | `redirect` | `MainLayout` / **staff** — redirect into the unified `/settings` «Простір» section (#6951); H-rows of `pages/settings/spec.md`. A first-load deep link here still opens on the Host facet. |
| `/admin/settings/messenger` | `Admin/Settings/Messenger/MessengerSettingsPage.razor` | `redirect` | gate / auth — a deep-link fallback (#3709) redirecting into `/settings?active=messenger`. |
| `/admin/settings/billing/plans` | `Admin/Settings/Billing/PlanComparisonPage.razor` | `page` | gate / auth — the in-app plan-comparison / upgrade destination (#3183/#4477); reached from the feed assist (`RoleBasedFeedAssistProvider.PlanComparison`), not a nav item |
| `/admin/settings/studio` | `Admin/Settings/StudioSettingsPage.razor` | `redirect` | `MainLayout` / **staff** — a deep-link fallback (#1890) redirecting into `/settings?active=space-profile`. |
| `/admin/settings/disciplines` | `Admin/Settings/DisciplinesSettingsPage.razor` | `redirect` | `MainLayout` / **staff** — a deep-link fallback (#1890) redirecting into `/settings?active=space-disciplines`; the host's discipline gate is raised by that category. |
| `/admin/settings/telegram` | `Admin/Settings/Telegram/TelegramSettingsPage.razor` | `redirect` | gate / auth — a deep-link fallback (#1890) redirecting into `/settings?active=telegram`. |

## Platform — `/platform/*` · `MainLayout`

Surfaces that administer the **platform**, not a studio. `PlatformAdmin` is authorization, not a facet
(DEC-075) — there is no ring to project these into, which is why they are dedicated routes and not feed
cells (`pages/platform/legal/spec.md` → *Why this is not a feed cell*).

**Nav entry point (#5612).** All four routes below were reachable only by typing the URL until #5612:
`FlowDock` is guarded to exactly three keys (`NavDockThreeKeysGuardTests`, page-canon §1) and, per the
line above, there is no feed ring to project into either — so the entry point is a conditional group in
`FlowAccountMenu` (`docs/ui/components/FlowAccountMenu/spec.md` § *#5612*), resolved by `MainLayout` from
the same `AuthorizationPolicies.PlatformAdmin` check each page already does in-page, and empty for every
other account. This closes the platform-admin slice of the row below (`page-canon.md`'s permission &
visibility section, still not written for the general case).

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/platform` | `Platform/Home/PlatformHomePage.razor` | `admin-op` | as below — the operator home: the queue rows (privacy requests, conversion leads, feedback, stuck outbox) and the «Розділи» list that is the door to most routes in this section |
| `/platform/studios` | `Platform/Studios/StudiosPage.razor` | `admin-op` | as below — studio directory; reached from «Розділи» |
| `/platform/studios/{StudioId:guid}` | `Platform/Studios/StudioDetailPage.razor` | `drill-in` | as below — reached from a row of `/platform/studios` |
| `/platform/practitioners` | `Platform/Practitioners/PractitionersPage.razor` | `admin-op` | as below — practitioner directory and catalogue hide (#5980); reached from «Розділи» |
| `/platform/roles` | `Platform/Roles/PlatformRolesPage.razor` | `admin-op` | as below — who holds which platform role, grant and revoke; reached from «Розділи» |
| `/platform/metrics` | `Platform/Metrics/MetricsPage.razor` | `admin-op` | as below — four independent metric sections; reached from «Розділи» |
| `/platform/feedback` | `Platform/Feedback/SupportInboxPage.razor` | `admin-op` | «Звернення» — the operator queue of support conversations (D52-X41); reached from a queue row of `/platform` |
| `/platform/feedback/legacy` | `Platform/Feedback/FeedbackQueuePage.razor` | `admin-op` | as below — the earlier feedback queue; reached from the last row of «Звернення» while an old feedback is open |
| `/platform/integrations` | `Platform/Integrations/IntegrationsOperabilityPage.razor` | `admin-op` | as below — cross-tenant integration failures and worker heartbeats (#5989). reached from «Розділи» (#6930; it had no inbound link before) |
| `/platform/notifications` | `Platform/Notifications/NotificationsOperabilityPage.razor` | `admin-op` | as below — notification delivery operability; reached from «Розділи» (#6930; it had no inbound link before) |
| `/platform/subscriptions/{Kind}/{SubjectId:guid}` | `Platform/Billing/SubscriptionDetailPage.razor` | `drill-in` | as below — one subscription's invoice detail (#5983); reached from `/platform/subscriptions` |
| `/platform/legal` | `Platform/Legal/LegalDocumentsPage.razor` | `admin-op` | auth + **platform-admin** gate rendered in-page (`IClientPermissionCheck` → `AuthorizationPolicies.PlatformAdmin`), not a route attribute — see the spec's *permission-denied* state and the note below |
| `/platform/legal/{Id:guid}` | `Platform/Legal/LegalDocumentEditorPage.razor` | `drill-in` | as above |
| `/platform/privacy-requests` | `Platform/Privacy/PrivacyRequestsPage.razor` | `admin-op` | as above — the operator queue for GDPR export/deletion requests (#3860). A request concerns a whole account, which spans studios, so a studio `Host` must never see it |
| `/platform/subscriptions` | `Platform/Billing/SubscriptionsPage.razor` | `admin-op` | as above — the subscription ledger and the only caller of `GrantSubscriptionDiscountHandler` (#4571). A `Host` who could comp their own studio's subscription is the authorization twin of a missing `TenantId` |
| `/platform/conversion-leads` | `Platform/Conversion/ConversionLeadsPage.razor` | `admin-op` | as above — the operator queue for public-visitor conversion leads (`pages/platform/conversion-leads/spec.md`); missing from this table until #5612 |
| `/platform/users` | `Platform/Users/UsersPage.razor` | `admin-op` | as above — read-only person lookup and duplicate-identity report (`pages/platform/users/spec.md`, #5879). No repair action: merge vs retire awaits a DEC (#5878). A lookup spans studios, so a studio `Host` must never reach it |
| `/platform/apps` | `Platform/Apps/PlatformAppsPage.razor` | `admin-op` | third-party apps for the operator (#13021, boards `PlatformApps*`): the developers, verify / suspend / reinstate with a reason; off without `Release.DeveloperPlatform.Operator`. Reached from the operator tree («Довіра») |
| `/platform/audit` | `Platform/Audit/AuditLogPage.razor` | `admin-op` | as above — the read side of the operator audit trail (`pages/platform/audit/spec.md`, #5973, ADR-0022): who did what to which subject, filterable by actor, action, subject, studio and period, paged, and **itself audited** (a `platform.audit.view` entry is written before any row is read). Append-only: no edit, delete or export. Reached from the platform home's «Розділи» list |
| `/platform/outbox` | `Platform/Outbox/StuckOutboxPage.razor` | `admin-op` | canon only (`pages/platform/outbox/spec.md`, #5987, parent #5969) — implementation not yet shipped. List read gated `PlatformSupport`, requeue gated `PlatformAdmin` (DEC-138); a requeue re-invokes every subscriber of a stuck message, so the subscriber list is shown before the action, per the idempotency census in `docs/architecture/domain-event-outbox.md` |

**Why the gate is in-page here.** A route-level `[Authorize(Policy = …)]` falls through
`Routes.razor` → `NotAuthorized` → `RedirectToSignIn`, which sends an authenticated-but-unauthorized
user to `/error/403`. That reads as a failure the user can fix, and the spec requires the opposite: a
signed-in Host must be told the platform owns these documents. The in-page check calls the SAME
evaluator (`IClientPermissionCheck` wraps `IAuthorizationService`), before any data call.

## Payments return — `MainLayout`

| Route | Page | Kind | Auth |
|---|---|---|---|
| `/payments/mono-terminal/return/{PaymentId:guid}` | `Payments/TerminalChargeReturnPage.razor` | `drill-in` | auth — the cold-return landing of a Monobank Tap-to-Phone deep-link handoff (#6424); entered from the payment provider, never from an in-app link (`docs/ui/pages/payments/mono-terminal/return/spec.md`) |

## Feed groups — the surface a route table cannot show

`/me/feed?group=<id>[&view=<id>]` is the shell's real navigation: most of what the retired `/admin/*` and
`/practitioner/*` routes above redirect to is a **cell** of the feed ring, not a page. A route table that
omits them describes a product with 138 doors and no rooms. **Source of truth is
`src/Web/FlowOS.Web.UI/Feed/FeedGroupPolicy.cs`** — this section is a reading of it on 2026-10-03, not a second
copy to maintain; where they differ, the code wins.

A facet sees a ring ranked by its own list (`HostRankOrder`, `TeacherRankOrder`, `StudentRankOrder`),
with «Актуальне» (`actual`) at the centre in all three:

| Facet | Cells, in rank order |
|---|---|
| Host (studio) | `actual` · `payments` · `clients` · `studio` · `bookings` · `orders` · `memberships` · `notifications` · `practitioners` · `favorites` · `host-leases` |
| Teacher | `actual` · `schedule` · `new-students` · `payments` · `bookings` · `favorites` · `studio-relations` |
| Student | `actual` · `enrollments` · `favorites` · `discover` |

A cell's rank is not its presence: `Resolve` decides per actor which cells are emitted (Pro-gated id
`orders` is absent on a non-Pro studio (the `products` catalogue left the feed for «Магазин» settings, #6956); `achievements` is hidden for everyone until #6274 (#6945); `host-leases` and `discover` carry
their own conditions), so read a rank list as an order, never as an entitlement.

**Retired cell ids are permanent aliases**, resolved by `FeedGroupPolicy.ResolveAlias` before the facet
switch — an old link, bookmark or redirect page must keep landing: `membership-plans` → `memberships`/`plans` (and, since #6955, the feed sends that pair on to `/settings?active=membership-plans`);
`slots` → `studio` or `schedule` / `all`; `waitlist` → `bookings`/`queue`; `spaces` → `schedule`/`spaces`;
`collaboration-requests` → `studio-relations`/`sent`; `leased-halls` → `studio-relations`/`leases`.
`pro-upgrade` was retired as a ring cell by #6490 (now in `FlowAccountMenu`).

## Reach-from — which surface leads to which

Measured in #6927 by searching every `.razor`/`.cs`/`.js`/`.html` under `src/` for each route's literal
prefix (comments stripped, the declaring file excluded). **A literal search under-counts**: it missed the
learning-path routes, whose base is chosen at run time (`LearningPathEditor.RouteBase`,
`LearningPathDetail`), and it cannot see a link built from a constant by concatenation — so a zero is a
prompt to look, never a verdict (`AGENTS.md` → *Evidence*).

| Class | Routes | Door |
|---|---|---|
| Chrome | `/`, `/calendar`, `/me/feed`, `/me/profile`, `/*/settings`, `/me/notifications`, `/me/feedback` | the shell: dock, top bar, `FlowAccountMenu` |
| Feed / assist | `/admin/*/new`, `/admin/*/…/edit`, `/practitioner/host-leases/new`, `/practitioner/rent-charges`, `/practitioner/students/invite`, `/practitioner/learning-paths/new`, `/practitioner/find-space` | `FeedPage` create triggers and `RoleBasedFeedAssistProvider` |
| Notification / email / bot | `/me/close/{id}`, `/admin/schedule/new`, `/practitioner/find-space`, `/account/verify-email`, `/account/reset-password` | `NotificationTarget`, adapters, `AccountEndpoints` |
| Server redirect, no link | `/account/telegram-signin/waiting`, `/me/settings/profile`, `/account/tenant-unavailable`, `/error/*`, `/payments/mono-terminal/return/{id}` | an endpoint, middleware or a payment provider sends the visitor there |
| Operator | `/platform/*` | `/platform` «Розділи» and queue rows, behind a `FlowAccountMenu` group |
| Redirect shim | 36 routes (the `redirect` rows) | mostly no inbound link by design — they exist for old links and bookmarks; a few (`/discover`) are an indirection every assist card links through |

**Confirmed orphans (a real page, no inbound link): 0.** The audit (#6927) found two, `/platform/integrations` and `/platform/notifications` — real pages listed nowhere, a gap the integrations spec had recorded itself; #6930 linked both from `/platform` «Розділи». A new orphan is a regression of this table, and nothing but a reader finds it: the guard checks the route list, not the doors.

**Suspects that turned out not to be orphans:** `/admin/settings/messenger` (a `redirect` fallback, #3709),
the `/me/bookings` · `/me/history` · `/me/membership` · `/me/reflection/{id}` ·
`/practitioner/collaborations/new` group (redirect shims this table recorded as live pages — corrected above),
and every `/admin/*` and `/practitioner/*` zero-link row, which is a shim by design.

## Notes on completeness

- **What `SitemapDocCoverageGuardTests` checks:** the set of routes declared by `@page` equals the set of routes
  written in the first cell of a table row in this file — both directions. It reads the cell position, not
  prose, so a route mentioned in a note neither satisfies nor breaks it.
- **What it does not check:** the `Kind`, `Layout` and `Auth` cells (a wrong `Kind` is exactly how
  `/me/bookings` stayed «page» after it became a redirect); the feed-group and reach-from sections above;
  and routes that are not `@page` — minimal-API endpoints, the Telegram Mini App bundle, `/sitemap.xml`.

- Every route above has a page file (scaffolded). Per-page **design completeness** (washi treatment, states) is NOT tracked here — that belongs to the visual audit (TRC-UI-VISUAL-AUDIT-001) and `page-canon.md` (planned). The ⚠️ items are concrete known issues carried from `ui-page-map-and-plan.md`.
- Auth/error pages exist but were flagged as lacking the washi design pass — confirm against the visual audit.
- For the role → visible-surface mapping (which nav items / actions each role sees and where the gate is enforced), see the planned `page-canon.md` permission & visibility section; it is not yet written.
