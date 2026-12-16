# Audit of `max-width` in `Pages/**` and `app.css` — D46-N6 (owner 2026-10-22)

> The rule: from 1024 px, with the rail on, the body of a page starts behind the rail with a 24 px gutter and runs to the right edge (24 px) or to a side panel — **no centring, no common `max-width`**. A block keeps a width only if its screen's board draws one: forms and the wizard — `DeskWizard`; settings — `DeskSettings`; sign-in — `AccountLayout` (400 px); the landing — `LandingLayout`; long text by its own board. A block with no board stretches to the column. Below 1024, and with `Release.Shell.DesktopRail` off, nothing changes.

Measured on `main` by reading every `max-width` declaration (comments stripped): **93 declarations**; **11 removed** under the rail (one block in `MainLayout.razor.css`, so a page's own stylesheet is not edited and the flag-off layout keeps its old width), the rest kept with the reason.

Measured live at 1440 and 1920 px (rail on): the body box of the feed, the calendar, «Зали», the schedule and the rest is `x = 132, width = window − 108 − 48` — the same as the calendar's.

| File | Selector | Value | Decision | Board / reason |
|---|---|---|---|---|
| Components/Pages/Account/AccountPage.razor.css | .acc-shell | 640px | keep | DeskSettings is the board of settings and account; its holder (D34) sets the width |
| Components/Pages/Account/SignInPage.razor.css | .auth-sheet > * | 400px | keep | AccountLayout (400 px) — the sign-in board |
| Components/Pages/Account/TenantUnavailablePage.razor.css | .tu-body | 260px | keep | a state / message block inside its own page, not a page body |
| Components/Pages/Admin/Settings/Billing/PlanComparisonPage.razor.css | .pc | 640px | keep | Tariff / Pricing boards (D51) set it |
| Components/Pages/CalendarPage.razor.css | .cal-shell | 960px | keep | the calendar — its own boards (Tesseract, C-slices) |
| Components/Pages/CalendarPage.razor.css | .cal-shell | none | keep | the calendar — its own boards (Tesseract, C-slices) |
| Components/Pages/Errors/ForbiddenPage.razor.css | .error-body | 280px | keep | a state / message block inside its own page, not a page body |
| Components/Pages/Errors/NotFoundPage.razor.css | .error-body | 280px | keep | a state / message block inside its own page, not a page body |
| Components/Pages/Errors/ServerErrorPage.razor.css | .error-body | 300px | keep | a state / message block inside its own page, not a page body |
| Components/Pages/Feedback/MeFeedbackPage.razor.css | .mf-shell | 560px | remove (≥1024, rail on) | no desk board (FeedbackForm phone only) |
| Components/Pages/Home.razor.css | .lp-section-inner | 1080px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-barrier-p | 34rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-t-sub | 22rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-scope-head | 40rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-scope-field | 40rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-faq-head | 36rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-faq-list | 44rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-faq-item .lp-faq-a | 40rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Home.razor.css | .lp-section-lede | 40rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Notifications/InboxConversation.razor.css | .ic-msg | 78% | keep | a bubble / name width inside a conversation, not a page body |
| Components/Pages/Notifications/InboxMessagesTab.razor.css | .ib-name | 62% | keep | a bubble / name width inside a conversation, not a page body |
| Components/Pages/Notifications/NotificationsPage.razor.css | .mn-shell | 560px | remove (≥1024, rail on) | no desk board for the list (Inbox phone only); the conversation keeps 1100 |
| Components/Pages/Notifications/NotificationsPage.razor.css | .mn-shell--convo | 1100px | keep | not a page-body limit (an inner block) |
| Components/Pages/Payments/TerminalChargeReturnPage.razor.css | .tcr-sub | 320px | keep | a state / message block inside its own page, not a page body |
| Components/Pages/Platform/Billing/SubscriptionsPage.razor.css | .sb | 720px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Conversion/ConversionLeadsPage.razor.css | .cl | 720px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Feedback/FeedbackQueuePage.razor.css | .fb-field | 160px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Feedback/FeedbackQueuePage.razor.css | .fb | 720px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Home/PlatformHomePage.razor.css | .ph | 640px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Legal/LegalDocumentEditorPage.razor.css | .le-editor | 640px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Legal/LegalDocumentsPage.razor.css | .lg-list | 720px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Privacy/PrivacyRequestsPage.razor.css | .pq | 720px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Platform/Roles/PlatformRolesPage.razor.css | .rl-sheet | 560px | keep | the /platform frame is its own task (#7552: rail, tree, list and panel) |
| Components/Pages/Practitioner/CollaborationsPage.razor.css | .cl-shell | 900px | remove (≥1024, rail on) | no desk board (phone Leaders only) |
| Components/Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor.css | .ch-editor-shell | 600px | keep | forms and the wizard — DeskWizard |
| Components/Pages/Practitioner/ContentHub/EditPlatformContentPage.razor.css | .ch-editor-shell | 600px | keep | forms and the wizard — DeskWizard |
| Components/Pages/Practitioner/FindHallPage.razor.css | .fh-shell | 560px | remove (≥1024, rail on) | no desk board (phone FindHall/BookHall only) |
| Components/Pages/Practitioner/FindSpacePage.razor.css | .fsp-shell | 900px | remove (≥1024, rail on) | no desk board (phone FindHall only) |
| Components/Pages/Practitioner/InstructorsPage.razor.css | .ins-shell | 900px | remove (≥1024, rail on) | no desk board (phone Leaders only) |
| Components/Pages/Practitioner/RentChargesPage.razor.css | .cl-shell | 900px | remove (≥1024, rail on) | no desk board (phone RentLedger only) |
| Components/Pages/Practitioner/SchedulePage.razor.css | .sc-shell | 900px | remove (≥1024, rail on) | no desk board in the index (phone Main/Calendar only) |
| Components/Pages/Practitioner/VenuesPage.razor.css | .ven-shell | 900px | remove (≥1024, rail on) | DeskHalls (on its branch): up to ~1100 px, aligned to the heading — the page is wider than that only because of the old rule; stretched until the board is on main |
| Components/Pages/Profile/PractitionerProfilePage.razor.css | .pp-state | 520px | keep | a state block of the profile, not the page body |
| Components/Pages/Public/BookingPage.razor.css | .bk-shell | 420px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/ContactsPage.razor.css | .ct | 700px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/ContactsPage.razor.css | .ct-lead | 60ch | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/ConversionFormPage.razor.css | .cf-shell | 560px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/ConversionFormPage.razor.css | .cf-dock | 516px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/DataDeletionPage.razor.css | .dd | 640px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/FeedbackPage.razor.css | .fb-shell | 560px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/FeedbackPage.razor.css | .fb-dock | 516px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/LegalDocumentPage.razor.css | .legal | 640px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/LegalDocumentPage.razor.css | .legal-state | 640px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/MembershipPurchasePage.razor.css | .mp-shell | 420px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PlatformContentPublicPage.razor.css | .pub-content-page | 720px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PlatformContentPublicPage.razor.css | .pub-content-img | 100% | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PractitionerDirectoryPage.razor.css | .pd-shell | 640px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PractitionerPublicProfilePage.razor.css | .pub-shell | 480px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PractitionerPublicProfilePage.razor.css | .pub-bio | 46ch | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PractitionerPublicProfilePage.razor.css | .pub-plate-wrap ::deep .pub-plate | 300px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PractitionerPublicProfilePage.razor.css | .pub-plate-wrap ::deep .pub-plate | 420px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PractitionerPublicProfilePage.razor.css | .pub-cta | 448px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PricingPage.razor.css | .pr | 900px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PricingPage.razor.css | .pr-lead | 62ch | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PricingPage.razor.css | .pr-scope | 62ch | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PublicContentPage.razor.css | .pub-content | 720px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PublicContentPage.razor.css | .pub-content-state | 720px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/PublicContentPage.razor.css | .pub-content-img | 100% | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioClassesPage.razor.css | .cls-shell | 480px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioClassesPage.razor.css | .cls-shell[data-view="month"] | 900px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioPublicHomePage.razor.css | .sh-shell | 56rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioPublicHomePage.razor.css | .sh-not-found | 32rem | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioPublicHomePage.razor.css | .sh-social | 300px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioPublicHomePage.razor.css | .sh-social | 420px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioPublicHomePage.razor.css | .sh-actions | 420px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioPublicHomePage.razor.css | .sh-about | 62ch | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/StudioShopPage.razor.css | .shp-shell | 480px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Public/VenuelessBookingPage.razor.css | .vlb-card | 420px | keep | public page — LandingLayout / public layouts, not the app shell |
| Components/Pages/Scheduling/EventWizardReviewStep.razor.css | .wzr-val | 70% | keep | forms and the wizard — DeskWizard |
| Components/Pages/Scheduling/EventWizardWhenStep.razor.css | .wzw .wzw-date | 260px | keep | forms and the wizard — DeskWizard |
| Components/Pages/Settings/SettingsPage.razor.css | .stg-loading | 560px | keep | DeskSettings is the board of settings and account; its holder (D34) sets the width |
| Components/Pages/Settings/SettingsPage.razor.css | .stg-outcome | 560px | keep | DeskSettings is the board of settings and account; its holder (D34) sets the width |
| Components/Pages/Student/FeedPage.razor.css | .me-shell | 720px | remove (≥1024, rail on) | feed cells incl. «Зали», «Оренда», «Учні», «Оплати»: DeskActual / DeskStudents / DeskCalMonth / DeskHalls / DeskMenu all start behind the rail and run to the right edge |
| Components/Pages/Student/StudentProfilePage.razor.css | .sp-state | 520px | keep | a state block of the profile, not the page body |
| Components/Pages/Student/StudentProfilePage.razor.css | .sp-skel-hero | 520px | keep | a state block of the profile, not the page body |
| Components/Pages/Student/TrustReflectionPage.razor.css | .tr-shell | 560px | keep | a form (the reflection) — DeskWizard |
| Components/Pages/Student/TrustReflectionPage.razor.css | .tr-hint | 280px | keep | a form (the reflection) — DeskWizard |
| Components/Pages/WhatsNew/WhatsNewPage.razor.css | .wn-shell | 560px | remove (≥1024, rail on) | no desk board (WhatsNew phone only) |
| wwwroot/css/app.css | .flow-page-empty | 680px | keep | an empty-state block, not a page body |
| wwwroot/css/app.css | .flow-form | 640px | keep | forms and the wizard — DeskWizard |
| wwwroot/css/app.css | .flow-data-grid.rz-data-grid | 100% | keep | 100% — not a limit |
| wwwroot/css/app.css | .flow-create-head | 680px | keep | forms and the wizard — DeskWizard |
| wwwroot/css/app.css | .flow-create-form | 640px | keep | forms and the wizard — DeskWizard |

**Not decided here (a defect for the screen's holder, not a guess):** the width of «Зали» when `DeskHalls` reaches `main` (~1100 px aligned to the heading); the settings and account width by `DeskSettings`; the conversation's 1100 px by its board.

## Re-measure 2026-12-15 (#12938)

| File | Class | Was | Decision | Board |
|---|---|---|---|---|
| Components/Pages/Student/MyMembershipsPage.razor.css | .mm | 540px | 760px from 1024 (#12942) | DeskMyMemberships — the 760 column of «Учні» (D52-X98) |
| Components/Shared/MyPaymentsBody.razor.css | .mp | 540px | 760px from 1024 (#12942) | DeskMyPayments — as above |
| Components/Shared/Settings/MyTeachersSettingsBody.razor.css | .mt | 540px | 760px from 1024 | DeskMyTeachers: the list column is 760 |
| Components/Shared/MySeekRequestsBody.razor.css | .msr | 540px | 760px from 1024 (already) | DeskMySeekRequests: the list column is 760 |
| Components/Pages/Student/MyPlansPage.razor.css | .mpl | 760px | keep | DeskMyPlans sets `max-width: 760px` on the body |
| Components/Pages/Notifications/MessagesPage.razor.css | .ms-shell | 560px | keep (a phone column) | every state of the page carries `ms-shell--convo` from 1024 (the list, the picker and the idle pane too), and that class sets `max-width: none`: the boards DeskInboxEmpty and DeskChat* are already what the page draws. Measured on staging 2026-12-16 at 1440: `.ms-shell` is 1309 px wide, `max-width: none`, classes `ms-shell--convo ms-shell--idle`. No board is missing |
| Components/Pages/Practitioner/TeacherStudentCardPage.razor.css | .tc | 640px | keep (below 1024 only) | from 1024 the card is a column of the `.tcs` grid (`minmax(0, 1fr) 380px`), so the 640 cap never binds; below 1024 the card is the whole page. The standalone route is the same page, so no desk board is missing: DeskMyStudents is it. What differs from DeskMyStudents is the proportion (the board: a 760 list column and a 520 right panel; the code: the list takes the rest and the card is 380), recorded as its own issue, not a width cap. Not measured live: the demo account has no students |
