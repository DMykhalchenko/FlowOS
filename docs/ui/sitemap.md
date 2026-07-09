# FlowOS Sitemap

Trace ID: TRC-UI-PLAN-001

Authoritative map of the **routable UI surface** — generated from the actual `@page` / `@layout` directives and folder-level `_Imports.razor` in `src/Web/FlowOS.Web/Components/Pages/**`. When routes change, update this file in the same PR.

## How layout & auth are resolved

- **App default layout** is `MainLayout` (`Components/Routes.razor` → `AuthorizeRouteView DefaultLayout="typeof(MainLayout)"`). A page with no `@layout` and in a folder whose `_Imports.razor` sets none uses `MainLayout`.
- **Folder-level layout defaults** (`_Imports.razor`): `Pages/Admin/**` → `AdminDisciplineGateLayout`, `Pages/Practitioner/**` → `PractitionerGateLayout`, `Pages/Student/**` → `StudentMeLayout`. A page may override with its own `@layout`.
- **Auth default**: pages require authentication by default (root `_Imports.razor` `@attribute [Authorize]`). Public pages must declare `[AllowAnonymous]`. Some pages add a policy gate (e.g. `AuthorizationPolicies.StudioStaff`).
- 6 layouts exist: `MainLayout`, `AccountLayout`, `LandingLayout`, `StudentMeLayout`, `PractitionerGateLayout`, `AdminDisciplineGateLayout` (`Components/Layout/*.razor`).

77 page files. `auth` column: `anon` = `[AllowAnonymous]`, `auth` = authenticated (default), `staff` = `StudioStaff` policy.

## Public / unauthenticated

| Route | Page | Layout | Auth |
|---|---|---|---|
| `/` | `Home.razor` | LandingLayout | anon |
| `/p/{Slug}` | `Public/PractitionerPublicProfilePage.razor` | LandingLayout | anon |
| `/p/{ActorSlug}/pages/{PageSlug}` | `Public/PlatformContentPublicPage.razor` | LandingLayout | anon |
| `/pages/{TenantSlug}/{Slug}` | `Public/PublicContentPage.razor` | LandingLayout | anon |
| `/s/{Slug}/classes` | `Public/StudioClassesPage.razor` | LandingLayout | anon |
| `/s/{Slug}/book/{SlotId:guid}` | `Public/BookingPage.razor` | LandingLayout | **auth** |

> The public funnel is served on `LandingLayout` (page-canon §130/§137); a guard
> (`PublicFunnelLandingLayoutGuardTests`) keeps `/p` · `/s` · `/pages` off the authenticated
> `MainLayout`. Auth stance: browsing (`/p`, `/s/.../classes`, `/pages/…`) is anonymous; **booking**
> (`/s/.../book/...`) is `[Authorize]` — the conversion point — and the sign-in `ReturnUrl` round-trips
> back to the booking after login.

## Account / auth — `AccountLayout`

| Route | Page | Auth |
|---|---|---|
| `/account/sign-in` | `Account/SignInPage.razor` | anon |
| `/account/register` | `Account/RegisterPage.razor` | anon (redirects to sign-in `?mode=register`) |
| `/account/forgot-password` | `Account/ForgotPasswordPage.razor` | anon |
| `/account/reset-password` | `Account/ResetPasswordPage.razor` | anon |
| `/account/verify-email` | `Account/VerifyEmailPage.razor` | anon |
| `/account/complete-facebook-signup-form` | `Account/CompleteFacebookSignupPage.razor` | anon |
| `/account/sign-out` | `Account/SignOutPage.razor` | auth |
| `/account/settings/security` | `Account/SecuritySettingsPage.razor` | auth (default layout) — deep-link fallback (#1890), redirects to `/me/settings?active=security` forwarding its query string (OAuth link/unlink status banner) |
| `/account/tenant-unavailable` | `Account/TenantUnavailablePage.razor` | anon (middleware redirect) |
| `/activate` | `Account/ActivateFacetPage.razor` | auth |

## Errors — `AccountLayout`

| Route | Page | Auth |
|---|---|---|
| `/error/404` | `Errors/NotFoundPage.razor` | anon |
| `/error/403` | `Errors/ForbiddenPage.razor` | anon |
| `/error/500` | `Errors/ServerErrorPage.razor` | anon |

## Onboarding — `AccountLayout`

| Route | Page | Auth |
|---|---|---|
| `/onboarding/host` | `Onboarding/HostOnboardingPage.razor` | auth |

## Top-level authenticated — `MainLayout`

| Route | Page | Auth |
|---|---|---|
| `/dashboard` | `DashboardPage.razor` | auth + `StudioStaff` view scope |
| `/calendar` | `CalendarPage.razor` | auth |
| `/discover` | `DiscoverPage.razor` | auth |

## Student / client — `/me/*` · `StudentMeLayout`

| Route | Page | Auth |
|---|---|---|
| `/me/feed` | `Student/FeedPage.razor` | auth |
| `/me/bookings` | `Student/MyBookingsPage.razor` | auth |
| `/me/membership` | `Student/MyMembershipPage.razor` | auth |
| `/me/history` | `Student/MyHistoryPage.razor` | auth |
| `/me/settings` | `Student/SettingsPage.razor` | auth |
| `/me/settings/disciplines` | `Student/DisciplinesSettingsPage.razor` | auth (overrides to `MainLayout`) |
| `/me/event/{SlotId:guid}` | `Student/EventDetailPage.razor` | auth |
| `/me/reflection/{OccurrenceId:guid}` | `Student/TrustReflectionPage.razor` | auth |

## Practitioner — `/practitioner/*` · `PractitionerGateLayout`

| Route | Page | Auth |
|---|---|---|
| `/practitioner/profile` | `Practitioner/PractitionerProfilePage.razor` (shared `Shared/Profile.razor`, own-mode) | auth |
| `/me/profile` | `Student/StudentProfilePage.razor` (shared `Shared/Profile.razor`, student variant) | auth |
| `/practitioner/schedule` | `Practitioner/SchedulePage.razor` | auth |
| `/practitioner/spaces` | `Practitioner/SpacesPage.razor` | auth |
| `/practitioner/find-space` | `Practitioner/FindSpacePage.razor` | auth |
| `/practitioner/trust` | `Practitioner/TrustLedgerPage.razor` | auth |
| `/practitioner/collaborations` | `Practitioner/CollaborationsPage.razor` | auth |
| `/practitioner/media-library` | `Practitioner/MediaLibraryPage.razor` | auth |
| `/practitioner/settings/disciplines` | `Practitioner/DisciplinesSettingsPage.razor` | auth (overrides to `MainLayout`) |
| `/practitioner/settings/practice` | `Practitioner/PracticeSettingsPage.razor` (practice qualities, rehomed from the retired edit-form) | auth |
| `/practitioner/content` | `Practitioner/ContentHub/PractitionerContentHubPage.razor` | auth |
| `/practitioner/content/new` | `Practitioner/ContentHub/CreatePlatformContentPage.razor` | auth |
| `/practitioner/content/{Id:guid}` | `Practitioner/ContentHub/EditPlatformContentPage.razor` | auth |
| `/practitioner/calendar` | `Practitioner/HostCalendarPage.razor` | auth |
| `/practitioner/payments` | `Practitioner/PaymentsPage.razor` | auth |
| `/practitioner/venues` | `Practitioner/VenuesPage.razor` | auth |

## Admin / studio — `/admin/*` · `AdminDisciplineGateLayout` (unless noted)

| Route | Page | Layout / Auth |
|---|---|---|
| `/admin/practitioners` | `Admin/PractitionerBrowsePage.razor` | gate / auth |
| `/admin/schedule` | `Admin/Schedule/ScheduleListPage.razor` | gate / auth |
| `/admin/schedule/new` | `Admin/Schedule/CreateSlotPage.razor` | gate / auth |
| `/admin/bookings` | `Admin/Bookings/BookingListPage.razor` | gate / auth — ⚠️ client filter is a raw GUID input (should be `FlowClientPicker`) |
| `/admin/bookings/new` | `Admin/Bookings/CreateBookingPage.razor` | gate / auth |
| `/admin/bookings/waitlist` | `Admin/Bookings/WaitlistPage.razor` | gate / auth |
| `/admin/attendance` | `Admin/Attendance/AttendancePage.razor` | gate / auth |
| `/admin/crm` | `Admin/Crm/ClientListPage.razor` | gate / auth |
| `/admin/crm/new` | `Admin/Crm/CreateClientPage.razor` | gate / auth |
| `/admin/crm/{ClientId:guid}` | `Admin/Crm/ClientDetailPage.razor` | gate / auth |
| `/admin/memberships` | `Admin/Memberships/MembershipListPage.razor` | gate / auth |
| `/admin/memberships/new` | `Admin/Memberships/CreateMembershipPage.razor` | gate / auth |
| `/admin/payments` | `Admin/Payments/PaymentListPage.razor` | gate / auth — ⚠️ status filter is an unstyled native `<select>` |
| `/admin/payments/checkout` | `Admin/Payments/CheckoutPage.razor` | gate / auth |
| `/admin/notifications` | `Admin/Notifications/NotificationsPage.razor` | gate / auth |
| `/admin/notifications/preferences` | `Admin/Notifications/NotificationPreferencesPage.razor` | gate / auth |
| `/admin/gamification` | `Admin/Gamification/GamificationPage.razor` | gate / auth — ⚠️ verify vs deprecated Щаблі/numeric-leaderboard decisions |
| `/admin/shop/products` | `Admin/Shop/ProductListPage.razor` | gate / auth — ⚠️ DataGrid overflows horizontally at 390px (no scroll wrapper) |
| `/admin/shop/products/new` | `Admin/Shop/CreateProductPage.razor` | gate / auth |
| `/admin/shop/orders` | `Admin/Shop/OrderListPage.razor` | gate / auth — ⚠️ same DataGrid overflow |
| `/admin/shop/orders/new` | `Admin/Shop/PlaceOrderPage.razor` | gate / auth |
| `/admin/content` | `Admin/Content/ContentHubPage.razor` | gate / auth |
| `/admin/content/new` | `Admin/Content/CreateContentPage.razor` | gate / auth |
| `/admin/content/{Id:guid}` | `Admin/Content/EditContentPage.razor` | gate / auth |
| `/admin/settings` | `Admin/Settings/SettingsPage.razor` | `MainLayout` / **staff** |
| `/admin/settings/studio` | `Admin/Settings/StudioSettingsPage.razor` | `MainLayout` / **staff** |
| `/admin/settings/disciplines` | `Admin/Settings/DisciplinesSettingsPage.razor` | `MainLayout` / **staff** |
| `/admin/settings/telegram` | `Admin/Settings/Telegram/TelegramSettingsPage.razor` | gate / auth |

## Notes on completeness

- Every route above has a page file (scaffolded). Per-page **design completeness** (washi treatment, states) is NOT tracked here — that belongs to the visual audit (TRC-UI-VISUAL-AUDIT-001) and `page-canon.md` (planned). The ⚠️ items are concrete known issues carried from `ui-page-map-and-plan.md`.
- Auth/error pages exist but were flagged as lacking the washi design pass — confirm against the visual audit.
- For the role → visible-surface mapping (which nav items / actions each role sees and where the gate is enforced), see the planned `page-canon.md` permission & visibility section; it is not yet written.
