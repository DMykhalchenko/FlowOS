// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Releases;

/// <summary>
/// The catalogue of declared release flags. A flag is declared here as a <c>static readonly</c>
/// <see cref="ReleaseFlag"/> and added to <see cref="All"/>; read it through
/// <see cref="IReleaseFlagGate"/>, never by its configuration key directly.
///
/// <para>The catalogue is intentionally empty until unfinished user-visible behaviour actually needs to
/// merge dark — a flag with no caller is a guard that decides nothing. How to declare one, its
/// default-off config convention, and the lifecycle are in <c>docs/architecture/feature-flags.md</c>
/// (TRC-FEATURE-FLAGS-001); when to flag is <c>docs/process/feature-flags.md</c>
/// (TRC-PROC-FEATURE-FLAGS-001).</para>
/// </summary>
public static class ReleaseFlags
{
    /// <summary>The in-app notifications raised when a release window's changelog is published
    /// (<c>ReleaseNotePublished</c>): the role-scoped "what's new" note (#6976 slice 2) AND the feedback
    /// submitter's "your reported issue shipped" note (#6977 released leg). The publication half (#6976 slice 1)
    /// is unconditional and observable on the What's New page; this flag gates only the HANDLERS that fan the
    /// event out to users. Both are release-triggered user-facing notifications off one event sharing one
    /// readiness condition, so they merge dark together and the weekly window can promote <c>main</c> without a
    /// half-built notification reaching real tenants, until the end-to-end window is verified on staging and the
    /// owner flips it on.</summary>
    public static readonly ReleaseFlag ReleaseNotifications = new(
        name: "Release.Delivery.ReleaseNotifications",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "In-app notifications on release-window publication: role-scoped what's-new (#6976) and the "
            + "feedback submitter released note (#6977). Dark until the end-to-end weekly window is verified on staging.");

    /// <summary>Every declared release flag. The lifecycle guards (owner/name/deadline/uniqueness) run
    /// over this collection, so a newly declared flag must be added here to be governed.</summary>
    public static readonly ReleaseFlag BookingEmbedWidget = new(
        name: "Release.Booking.EmbedWidget",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The embeddable booking widget's framed page /embed/s/{slug} (ADR-0024, #7250). Dark — the frame is "
            + "refused for every studio — until the loader script (#7251) exists and the flow is verified from a cross-site page.");

    /// <summary>The five-step event wizard that replaces the flat create form «Нове заняття» (D13-W1…W5 = DEC-204, #7317). It is built in slices —
    /// the shell, then the rows of each step — and each slice merges dark: a half-built wizard must never replace a working form in front of a
    /// studio. Flipped on by the owner once all five steps and the edit overview are done and verified on staging with the real action; the
    /// flat form is then deleted with this flag.</summary>
    public static readonly ReleaseFlag SchedulingEventWizard = new(
        name: "Release.Scheduling.EventWizard",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The five-step event wizard (#7317, D13-W1…W5) in place of the flat create form. Dark until all five steps are built and "
            + "the create flow is verified on staging with the real action; then the flat form goes with the flag.");

    /// <summary>The event wizard for a teacher who organises «особисто» (D21-O2, #7431): «особисто» in the organiser sheet stays in the wizard instead of leading
    /// to the flat venue-less form, and the steps for it — «Веде», «Де» with the rented halls, the payment terms and their lock — are built in slices. Each slice merges
    /// dark: a half-built path must never replace a working one in front of a teacher. Flipped on by the owner once the steps are done and verified on staging with the
    /// real action; the flat venue-less form is then deleted with this flag.</summary>
    public static readonly ReleaseFlag SchedulingEventWizardSelf = new(
        name: "Release.Scheduling.EventWizardSelf",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The event wizard's «особисто» organiser path (#7431, D21-O2) in place of the flat venue-less form. Dark until its steps are built and the create "
            + "flow is verified on staging with the real action; then the flat form goes with the flag.");

    /// <summary>The occurrence of a class with no studio (DEC-364, #7393): the clock opens one for an independent teacher's venue-less class, so the teacher and the
    /// students meet attendance, reflections and a profile entry for a class that had none. It merges dark because the closing reminder and the closed-class email
    /// both need a tenant and a studio-less class gets neither yet, and because it is not verified on staging with a real venue-less class.</summary>
    public static readonly ReleaseFlag AttendanceStudioLessOccurrence = new(
        name: "Release.Attendance.StudioLessOccurrence",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The sweeper opens an occurrence for a venue-less teacher's class (#7393, DEC-364). Dark until it is verified on staging with a real "
            + "venue-less class and the owner decides how the missing reminder and closed-class email are handled.");

    /// <summary>The five-step premises wizard «Нове приміщення» (D16-S1…S6 = DEC-224, #7359) in place of the flat hall form at
    /// <c>/practitioner/venues/new</c>. Built in slices — the host and the shell, then the rows of each step, the price step last — and each slice merges
    /// dark: a half-built wizard must never replace a working form in front of a studio. Flipped on by the owner once the steps are done and the create flow
    /// is verified on staging with the real action; the flat form goes with this flag. Replacing <c>/onboarding/host</c> is a separate, last slice behind the
    /// same flag (owner, 2026-10-18).</summary>
    public static readonly ReleaseFlag SpacesPremisesWizard = new(
        name: "Release.Spaces.PremisesWizard",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The five-step premises wizard (#7359, D16-S1…S6) in place of the flat hall form. Dark until the steps are built and the create flow is "
            + "verified on staging with the real action; then the flat form goes with the flag.");

    /// <summary>«Знайти зал» (#7361): a practitioner's search for a hall to rent by the hour and the rental sheet that books it — the launcher tile, the page at
    /// <c>/practitioner/find-hall</c> and so the only way to reach the rental request. It merges dark because the sheet creates a real request and an action item for
    /// a host, and the duplicate Pending request and the server-side practitioner check are still open (#8008, P1). Flipped on at the owner's word once #8008 is merged.</summary>
    public static readonly ReleaseFlag LeasingFindHall = new(
        name: "Release.Leasing.FindHall",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The «Знайти зал» tile, page and rental sheet (#7361, slices 2–3). On at staging; dark in production until #8008 (duplicate "
            + "Pending request, server-side practitioner check) is merged and the owner says so.");

    /// <summary>The one-line class row of the feed and the calendar (D13-R1…R7 = DEC-201, #7315): one state, at most two marks, an alert line only when someone must
    /// act, in place of the person-focus row for a class. It is built in slices — the row, then the alerts that need order data, then the calendar's day list — and
    /// each slice merges dark: a half-built row must never replace the row a studio and its students read today. Flipped on by the owner once the slices are done and
    /// verified on staging with the real action; the person-focus row for a class is then deleted with this flag.</summary>
    public static readonly ReleaseFlag FeedClassRow = new(
        name: "Release.Feed.ClassRow",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The one-line class row (#7315, D13-R1…R7) in place of the person-focus row for a class. Dark until the row, its alerts and the calendar "
            + "day list are built and verified on staging with the real action; then the old row goes with the flag.");

    /// <summary>The notice to the people booked into a class when its time, place or price changes (#8129, owner 2026-10-20): in-app and a MANDATORY e-mail, once per edit.
    /// It reaches real people and cannot be unsubscribed from, and the edit that triggers it comes from the wizard AND from the flat form, so the event wizard's own flag
    /// does not hold it back. It merges dark: the wording is a draft the owner edits and the rendered letter is read on staging first (its mail goes to the sink there,
    /// #8029). Flipped on in production at the owner's word.</summary>
    public static readonly ReleaseFlag NotificationsClassTermsChanged = new(
        name: "Release.Notifications.ClassTermsChanged",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Tell the booked when a class's time, place or price changes (#8129): in-app + mandatory e-mail. On at staging (mail to the sink); dark in "
            + "production until the owner has read the letter on staging and says so.");

    /// <summary>The «Календар» on a phone by the boards (owner 2026-10-21, #8201 / C6): the month as numbers with a dot per role under each date, the list of the day's classes beneath it
    /// (the D13 class row), the board's header and the filter's button. It is built in slices and each merges dark: a half-built phone calendar must never replace the working one
    /// in front of a person. Flipped on by the owner once the zones match the boards on staging; the old phone layout is then deleted with this flag.</summary>
    public static readonly ReleaseFlag CalendarPhoneBoards = new(
        name: "Release.Calendar.PhoneBoards",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The phone «Календар» by the boards CalendarMonth / Calendar (#8201, C6) in place of the current phone layout. Dark until its zones match the boards on staging; "
            + "then the old phone layout goes with the flag.");

    /// <summary>The detail of a class the person only FOLLOWS (board EventFollower, DEC-377 / #8350): the public view — time, place, who leads, «Є місця» with no count and no names, price —
    /// instead of the detail of a class they could book as a stranger, read through EventAccess. It is the first screen to be drawn from the stored person · occurrence relation, and the rest
    /// of the detail (the owner's combinations, the student's) follows it, so it merges dark: a half-moved detail must never replace the one a person reads today. Flipped on by the owner once
    /// the detail reads every relation through EventAccess and is verified on staging with the real action; the old per-role branches of the detail are then deleted with this flag.</summary>
    public static readonly ReleaseFlag CalendarFollowerDetail = new(
        name: "Release.Calendar.FollowerDetail",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The class detail for a follower by the board EventFollower, read through EventAccess (#8350, DEC-377). Dark until the detail reads every relation through "
            + "EventAccess and is verified on staging; then the old per-role branches of EventDetail go with the flag.");

    /// <summary>The class detail of a student who has not booked it (board Detail, #8254): a sheet body — hero with the space chip, the class name in the serif with its day · time · hall line, the strip
    /// of three (places · price · format), the teacher and space rows, the place's conditions, what is near, and the cancellation line — in place of the page-shaped body with a label table. It changes
    /// what every not-booked student reads, so it merges dark and the owner flips it once the zones match the board on staging; the old not-booked body is deleted with this flag.</summary>
    public static readonly ReleaseFlag CalendarStudentDetail = new(
        name: "Release.Calendar.StudentDetail",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The not-booked student's class detail by the board Detail (#8254): hero, serif title, strip of three, teacher and space rows, conditions, cancellation line. "
            + "Dark until it matches the board on staging; then the old not-booked body goes with the flag.");

    /// <summary>The desktop navigation rail (owner 2026-10-21, P0 «Оболочка»; D46-N5 / DEC-349): from 1024 px the left rail `FlowRail` — wordmark, avatar, bell, then Актуальне · Календар · Огляд · Учні · Зали · Магазин · Меню — replaces the
    /// header and the bottom dock. It changes the frame of every desktop page, so it merges dark and the owner flips it; the old header + dock are deleted with this flag.</summary>
    public static readonly ReleaseFlag ShellDesktopRail = new(
        name: "Release.Shell.DesktopRail",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The desktop rail FlowRail (D46-N5) in place of the header and the bottom dock from 1024 px (P0 «Оболочка», 2026-10-21). Dark until the owner says so; "
            + "then the old desktop header + dock go with the flag.");

    /// <summary>The «Меню» by the board `Menu` (owner 2026-10-22, P0 «Оболочка»): the launcher sheet as the screen the board draws — full height, no scrim, the header and the dock visible — with the sections «Моє» ·
    /// «Мої простори» · «Викладання» · «Інше» in place of the grid of tiles. It replaces the main navigation, so it merges dark; the owner flips it at promotion, and not before the row captions have
    /// their readers. The tile grid goes with this flag.</summary>
    public static readonly ReleaseFlag ShellMenuBoard = new(
        name: "Release.Shell.MenuBoard",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The «Меню» by the board Menu (sections, the space card with chips, no tiles) in place of the launcher's grid of tiles. Dark in production until the row captions have their "
            + "readers and the owner says so; then the grid goes with the flag.");

    /// <summary>DEC-415 (#10646, owner 17.11): the platform operator's «Видати Pro» and «Призупинити Pro» on the subscriptions pages — one reasoned, audited action each, Admin only. It adds keys that change what a
    /// subject can do, so it merges dark; the owner flips it after staging shows a real grant (Pro to demo-collab) and the booking through the widget.</summary>
    public static readonly ReleaseFlag PlatformOperatorPro = new(
        name: "Release.Platform.OperatorPro",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The operator's «Видати Pro» / «Призупинити Pro» keys and forms (DEC-415). Dark until a real grant on staging is read through the widget; then the flag goes and the keys stay.");
    /// <summary>D52-N17 (#10622, owner 17.11): «Плани навчання» of a space and of a teacher and «Мої викладачі» of a student leave `/settings?active=` for their own routes — `/admin/learning-paths`,
    /// `/practitioner/learning-paths`, `/me/teachers` — with the «Меню» entries pointing there and the old `?active=` links redirecting to them. It changes where three menu entries lead, so it merges
    /// dark; the owner flips it once the pages match their boards on staging. The settings categories and the redirect table go with this flag.</summary>
    public static readonly ReleaseFlag MenuOwnPages = new(
        name: "Release.Menu.OwnPages",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The own routes of «Плани навчання» (space, teacher) and «Мої викладачі» in place of the settings categories (D52-N17). Dark until the pages are read against their boards on staging; "
            + "then the settings categories and their ?active= branch go with the flag.");

    /// <summary>The author's own requests and drafts in the phone «Календар» (board MyRequestsCalendar, #8266 slices b / c, DEC-373): a hollow dot on the day of a request, the rows with the dashed chips
    /// «чекає підтвердження» / «чернетка» and the group «Без дати». It lives inside the phone calendar, so it also needs <c>Release.Calendar.PhoneBoards</c>. It merges dark: a row that opens nothing yet
    /// (the wizard on «Перевірка» is the next slice) must not reach a person. Flipped on by the owner once the tap leads somewhere and staging shows the real request.</summary>
    public static readonly ReleaseFlag CalendarMyRequests = new(
        name: "Release.Calendar.MyRequests",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "Requests and drafts of the author in the phone «Календар» by the board MyRequestsCalendar (#8266). Dark until the tap opens the wizard on «Перевірка» and staging shows "
            + "a real request; then the flag goes.");

    /// <summary>The form of <c>/bring-flowos</c> by the boards BringFlowOS, BringFlowOSError and BringFlowOSDone (DEC-312, #7575 layer 2/3): the role, the space's name, the city and one contact (a phone or a
    /// Telegram handle) in place of the name, e-mail and discipline of the locale-density form, with the consent line under «Надіслати». The endpoint already takes both shapes (layer 1/3); this flag
    /// holds back only the form. It merges dark because the form changes what a stranger is asked on the one public surface they meet us on, and the list in <c>/platform/conversion-leads</c> does
    /// not show the new fields yet (layer 3/3). Flipped on by the owner once the list shows them; the old form goes with this flag.</summary>
    public static readonly ReleaseFlag ConversionOwnerRequest = new(
        name: "Release.Conversion.OwnerRequest",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The owner's request form of /bring-flowos by the boards (#7575, DEC-312) in place of the locale-density form. Dark in production until "
            + "/platform/conversion-leads shows the role, the space and the contact (layer 3/3) and the owner says so; then the old form goes with the flag.");

    /// <summary>Whose booking it is (DEC-276 items 2–4, #7480): a practitioner's class in a studio's hall is booked by the student's own actor under the hall's
    /// tenant, with no studio <c>Client</c> minted for the person. The call points that used to ask «does the slot have a tenant» ask the owner of the slot instead.
    /// It merges dark because the route is switched on call point by call point across several PRs, and a rented-hall booking made through the first door must
    /// never reach a path that still resolves a host <c>Client</c>. Flipped on by the owner once every call point routes by owner and the flow is verified on staging
    /// with the real action; until then a practitioner's class in a hall is booked as before.</summary>
    public static readonly ReleaseFlag BookingRouteByOwner = new(
        name: "Release.Booking.RouteByOwner",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "A booking of a practitioner's class in a studio's hall belongs to the student's actor under the hall's tenant (#7480, DEC-276). Dark until every "
            + "call point routes by the slot's owner and the flow is verified on staging; then the old per-call-point tenant condition goes with the flag.");

    /// <summary>«Додайте адресу заняття» (INV-SCH-020, #8950): the item that asks a practitioner for the place of an in-person class with no studio made before the
    /// rule. The clock opens it (layer 3); its row in «Потребує дії» and the wizard's «Де» step that takes the place are layer 4, by the boards. It merges dark so
    /// the feed never draws an item that the board has not yet given a row.</summary>
    public static readonly ReleaseFlag SchedulingClassPlaceItem = new(
        name: "Release.Scheduling.ClassPlaceItem",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The item «Додайте адресу заняття» for a class with no studio and no place (#8950, INV-SCH-020). Dark until its row and the place field are built "
            + "by the boards (layer 4) and verified on staging; then the flag goes.");

    /// <summary>«Walk-in без відмітки» (DEC-362, #7921): the host item that asks for a presence mark, or a cancel, for a walk-in booking nobody marked 10 minutes after it was
    /// made. The clock opens it; its row and sheet are the second layer, by the boards. It merges dark so the feed never draws an item the board has not given a row.</summary>
    public static readonly ReleaseFlag AttendanceWalkInUnmarkedItem = new(
        name: "Release.Attendance.WalkInUnmarkedItem",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The item «Walk-in без відмітки» for a walk-in booking left without a presence mark (#7921, DEC-362). Dark until its row and sheet are built by the "
            + "board (layer 2) and verified on staging; then the flag goes.");

    /// <summary>«Скасувати, якщо мало записів» (D52-B1, #10300): the clock that cancels a class with fewer bookings than its rule asks by the chosen time before the start.
    /// The rule can be stored from layer 1; this flag only lets the clock ACT on it, and it merges dark until the screens that set the rule (layer 3) are verified on
    /// staging — a class must not be cancelled by a rule nobody could see.</summary>
    public static readonly ReleaseFlag SchedulingMinBookingsCancel = new(
        name: "Release.Scheduling.MinBookingsCancel",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The automatic cancellation of a class with too few bookings (#10300, D52-B1). Dark until the wizard, the edit form, «Перевірка» and the space default "
            + "that set the rule are built by the boards (layer 3) and the cancellation is verified on staging; then the flag goes.");

    /// <summary>«Хто прийшов» (DEC-211, #7351): the roster of a class as the sheet of D14 — a switch per student, the payment mark and «Прийняти», and the dock «Назад · Усі прийшли · Готово».
    /// Dark until the sheet is verified on staging; then the old list of buttons goes with the flag.</summary>
    public static readonly ReleaseFlag AttendanceWhoCameSheet = new(
        name: "Release.Attendance.WhoCameSheet",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The sheet «Хто прийшов» in place of the roster's Present/Absent buttons (#7351, DEC-211). Dark until it is verified on staging; then the old rows go with the flag.");

    /// <summary>Correcting the roster of a class that is over (DEC-390, #9161): inside 48 hours of its end the host, the conductor or the studio owner removes a person added by mistake,
    /// adds one who was missed, and flips a wrong mark, on the boards AttendSealed. The domain, the handlers and the letters are merged and have no door without this flag.
    /// Dark until it is verified on staging with the real action.</summary>
    public static readonly ReleaseFlag AttendanceSealedRosterCorrection = new(
        name: "Release.Attendance.SealedRosterCorrection",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The door to correcting the list of a class that is over (#9161, DEC-390). Dark until it is verified on staging with the real action; then the flag goes.");

    /// <summary>«Скоро» (DEC-273, #8762): the strip at the top of «Актуальне» for the student's next booked class when it starts within the threshold — minutes left, the name,
    /// the time and the hall, «Маршрут» and ✕. Dark until it is verified on staging; then the flag goes.</summary>
    public static readonly ReleaseFlag FeedSoonBanner = new(
        name: "Release.Feed.SoonBanner",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The «Скоро» strip of the board ActualSoon at the top of «Актуальне» (#8762, DEC-273). Dark until it is verified on staging.");

    /// <summary>Sign-in through the platform Telegram bot (#9152, owner 2026-10-30: the bot is not needed): the Telegram row of the sign-in door and of the «Інші способи» sheet, and the
    /// start of the Telegram sign-in. It is also what the platform-webhook monitor answers to — with the flag off the monitor does not call Telegram, so a bot whose token Telegram
    /// refuses does not write an Error every three minutes. The way is hidden the way a way the host has not configured is (D52-S5); nothing is deleted. Flipped on by the owner
    /// when the bot is wanted again; deleted with the Telegram sign-in if it is not.</summary>
    public static readonly ReleaseFlag AccountTelegramSignIn = new(
        name: "Release.Account.TelegramSignIn",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Sign-in through the platform Telegram bot and its webhook monitor (#9152). Dark in production and at staging — the bot is not needed (production token also refused, 401); "
            + "the owner turns it on when the bot is wanted again.");

    /// <summary>«Що викладаю» of a teacher by the boards TeachDisc / TeachDiscDetail / DiscTaxonomy (#9311, D49): «Мої» with ★ and the year, the nine directions as folds, «Для кого»,
    /// the teacher's own discipline, the detail sheet. Built in layers over a domain that grew first (★, year, certificate, own, audiences); the screen merges dark and replaces the
    /// flat chip list in the teacher's disciplines settings only when the flag is on. The old list goes with the flag.</summary>
    public static readonly ReleaseFlag PractitionerDisciplinesBoard = new(
        name: "Release.Practitioner.DisciplinesBoard",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The teacher's «Що викладаю» by the TeachDisc boards (#9311) in place of the flat chip list. Dark until it is checked on staging with the real action "
            + "(choose, ★, year, own, «Для кого») and the owner says; the four sensitive audiences stay locked until the privacy review (DEC-354).");

    /// <summary>The landing's «Напрями» section and its item in the public bar, by the boards LandingDirections / LandingPhoneDirections (#7688 layer 4/4, D51-L2…L7, D44-R3):
    /// nine directions, each leading to the catalogue filtered by it (<c>/practitioners?dir=</c>, #7687), «Для кого» with the four audiences that stay dashed «незабаром»
    /// until the privacy review (DEC-354), and the card for a skill that is in no list. It merges dark; the owner turns it on once the section is checked on staging and the
    /// links are clicked. The section is then unconditional and the flag goes.</summary>
    public static readonly ReleaseFlag LandingDirections = new(
        name: "Release.Landing.Directions",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The landing's «Напрями» section and its bar item (#7688, D51). Dark until the owner has checked it on staging against the boards and the "
            + "«Знайти →» links to /practitioners?dir= with a real click.");

    /// <summary>The class catalogue — <c>/classes</c>, <c>/classes/{city}</c>, <c>/classes/{city}/{group}</c>, <c>/classes/online/{group}</c> (#9976, visibility baseline §4). A page type FlowOS does not have
    /// yet: classes across spaces, with an existence threshold (Absent 404 / Thin noindex / Indexable in the sitemap). It merges dark because the page bodies wait for their boards (D52-C13/C13a,
    /// the owner's approval) and because the thresholds are fixed from the real supply, which the operator reads first (<c>GET /api/platform/class-catalogue/supply</c>). While it is off the routes are
    /// unknown routes (a 404), no link to them is drawn and no sitemap entry names them. Flipped on by the owner after the supply print and the boards; the flag goes with the last guard of §4.7 green.</summary>
    public static readonly ReleaseFlag ClassesCatalogue = new(
        name: "Release.Classes.Catalogue",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The class catalogue /classes/{city}/{group} (#9976): classes across spaces with an existence threshold. Dark until the boards of §4.8 are approved and the owner has read the "
            + "real supply and fixed the thresholds; then the flag goes.");

    /// <summary>The review account (#10222, DEC-401): an account a platform admin made for an external reviewer (Meta App Review) is exempt from the phone gate until its 30-day expiry —
    /// the claims factory emits the exemption claim and the shell's account-key gate honours it only while this flag is on. Built in layers; with the flag off nothing changes for anyone.
    /// On at staging for the live check; on in production only for the days a review runs, by the owner's word; deleted with the last layer's removal.</summary>
    public static readonly ReleaseFlag AccountReviewAccount = new(
        name: "Release.Account.ReviewAccount",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The phone-gate exemption of a time-limited review account (#10222, DEC-401). On at staging; off in production until a review runs and the owner says so.");

    /// <summary>The space's Google Business Profile (#10258, google-integration-v2.md G4): connect it in «Інтеграції», then take the name, address and phone into the space page and point the
    /// profile's booking link at the space's page. Dark because the Business Profile API has zero quota until Google approves the access request, so a connected profile cannot yet be read; and
    /// because <c>business.manage</c> is a sensitive scope that needs the verification. On at staging for the live check; on in production by the owner's word once Google approved the request.</summary>
    public static readonly ReleaseFlag IntegrationsGoogleBusinessProfile = new(
        name: "Release.Integrations.GoogleBusinessProfile",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The space's Google Business Profile: connect, import into the space page, the booking link (#10258, G4). Dark until Google approves the Business Profile API access request.");

    /// <summary>The Google Meet link of an online class (DEC-406, #10259): the wizard offers «Google Meet» beside «Своє посилання», and FlowOS asks Google for the link on the class's
    /// calendar event and puts it on the class. Dark because it is built in layers (the worker first, then the wizard choice and the draft row), because «who may join the room» is
    /// not yet observed on staging, and because nothing here has been walked with a real account. On at staging for the walk; on in production by the owner's word.</summary>
    public static readonly ReleaseFlag IntegrationsGoogleMeetLink = new(
        name: "Release.Integrations.GoogleMeetLink",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The Google Meet link of an online class: the wizard choice, the worker, the draft's state (#10259, DEC-406). Dark until walked on staging with a real account.");

    /// <summary>The power-outage line on a class (#10379, DEC-409): the planned outage window of the premises' queue, read from the open data <c>outage-data-ua</c>, shown next to the class on its day as information only —
    /// no slot status, no rule, no notification. Built in layers: the measurement, the platform poll and the read model, then the queue setting and the line (which wait for their boards). Dark until the boards are approved and
    /// the line has been walked at staging with a real queue. On at staging for the walk; on in production by the owner's word.</summary>
    public static readonly ReleaseFlag IntegrationsPowerSchedule = new(
        name: "Release.Integrations.PowerSchedule",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The power-outage information line on a class and the platform poll behind it (#10379, DEC-409). Dark until the boards of the queue field and the line are approved.");

    /// <summary>The Zoom room of an online class (#10371, #10373, zoom-integration.md): a person connects their own Zoom, the wizard offers «Zoom» beside «Своє посилання» and «Google Meet», and the class is created already carrying
    /// the Zoom join link (no draft states, DEC-410). Built in layers (the connection and adapter, the create-page order, the wizard choice), and nothing here has been walked with a real licensed and a real Basic Zoom
    /// account. Dark until that walk is recorded. On at staging for the walk (owner rule); on in production by the owner's word.</summary>
    public static readonly ReleaseFlag IntegrationsZoom = new(
        name: "Release.Integrations.Zoom",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The Zoom room of an online class: the person's Zoom connection, the wizard choice, the meeting made when the class is saved (#10371, #10373, DEC-410). Dark until walked with a real licensed and a real Basic account.");

    /// <summary>The real air-alarm signal source (#10378, DEC-409): the platform polls the provider (alerts.in.ua first) and records the state of each region unit, which the space's alarm rule later reads. Built in layers: the adapter and the
    /// held state first, then the space's region binding and the setting «Джерело сигналу», then the Scheduling consumer, then the manual signal (the last three wait for their boards). Dark because the provider token has not been issued and nothing here
    /// has been read against the real provider. On at staging for the live check; on in production by the owner's word.</summary>
    public static readonly ReleaseFlag IntegrationsAirAlarmSource = new(
        name: "Release.Integrations.AirAlarmSource",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The real air-alarm source: the platform poll of the provider, the held region state, then the space binding and the Scheduling consumer (#10378, DEC-409). Dark until the token is issued and the poll is read against the real provider.");

    public static readonly IReadOnlyList<ReleaseFlag> All = [ReleaseNotifications, BookingEmbedWidget, SchedulingEventWizard, SchedulingEventWizardSelf, SchedulingClassPlaceItem, AttendanceWalkInUnmarkedItem, SchedulingMinBookingsCancel, AttendanceStudioLessOccurrence, AttendanceWhoCameSheet, AttendanceSealedRosterCorrection, SpacesPremisesWizard, LeasingFindHall, FeedClassRow, NotificationsClassTermsChanged, CalendarPhoneBoards, CalendarFollowerDetail, CalendarStudentDetail, ShellDesktopRail, ShellMenuBoard, MenuOwnPages, PlatformOperatorPro, CalendarMyRequests, ConversionOwnerRequest, BookingRouteByOwner, FeedSoonBanner, AccountTelegramSignIn, PractitionerDisciplinesBoard, LandingDirections, ClassesCatalogue, AccountReviewAccount, IntegrationsGoogleBusinessProfile, IntegrationsGoogleMeetLink, IntegrationsPowerSchedule, IntegrationsZoom, IntegrationsAirAlarmSource];
}
