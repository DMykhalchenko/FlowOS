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

    /// <summary>The occurrence of a class with no studio (DEC-364, #7393): the clock opens one for an independent teacher's venue-less class, so the teacher and the
    /// students meet attendance, reflections and a profile entry for a class that had none. It merges dark because the closing reminder and the closed-class email
    /// both need a tenant and a studio-less class gets neither yet, and because it is not verified on staging with a real venue-less class.</summary>
    public static readonly ReleaseFlag AttendanceStudioLessOccurrence = new(
        name: "Release.Attendance.StudioLessOccurrence",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "The sweeper opens an occurrence for a venue-less teacher's class (#7393, DEC-364). Dark until it is verified on staging with a real "
            + "venue-less class and the owner decides how the missing reminder and closed-class email are handled.");

    /// <summary>«Знайти зал» (#7361): a practitioner's search for a hall to rent by the hour and the rental sheet that books it — the launcher tile, the page at
    /// <c>/practitioner/find-hall</c> and so the only way to reach the rental request. It merges dark because the sheet creates a real request and an action item for
    /// a host, and the duplicate Pending request and the server-side practitioner check are still open (#8008, P1). Flipped on at the owner's word once #8008 is merged.</summary>
    public static readonly ReleaseFlag LeasingFindHall = new(
        name: "Release.Leasing.FindHall",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The «Знайти зал» tile, page and rental sheet (#7361, slices 2–3). On at staging; dark in production until #8008 (duplicate "
            + "Pending request, server-side practitioner check) is merged and the owner says so.");

    /// <summary>«Шукаю» kind 3 (D52-X63b, #12320): a teacher looks for a hall — the request from «Знайти зал» and «Викладання», «Шукають зал» at the host, «Запропонувати зал» and
    /// «Забронювати», the public «Шукають зал» and the match notice. Built as a stack of layers and dark until they are merged and walked: a request no host can see or answer means nothing.</summary>
    public static readonly ReleaseFlag LeasingSeekHall = new(
        name: "Release.Leasing.SeekHall",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "«Шукаю» kind 3 (#12320, D52-X63b): a teacher's hall request, the host's offer and the public page. Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>The door to the sheet «Як пройшло?» as a row of «Потребує дії» (D20-T1, board ActualReflect, #12046): «вчора 19:00 · Вечірня віньяса · як пройшло? ·
    /// Відповісти», in place of the trust card in the stream. Dark until the row is verified on staging with the real action; then the card goes with the flag.</summary>
    public static readonly ReleaseFlag FeedReflectionRow = new(
        name: "Release.Feed.ReflectionRow",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The D20-T1 row «… · як пройшло? · Відповісти» in «Потребує дії» (#12046, board ActualReflect) in place of the trust card in the stream. "
            + "Dark in production until it is verified on staging with the real action and the owner says so; then the card goes with the flag.");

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

    /// <summary>The payer's letter «Оплату отримано» (D50-S1, DEC-337, #10568): once for every settled payment, with the sum and the sentence that it is not a fiscal receipt. It reaches real payers and is a
    /// MANDATORY e-mail, so it merges dark; the owner reads the rendered letter on staging (mail goes to the sink there) and says so.</summary>
    public static readonly ReleaseFlag NotificationsPayerPaymentReceived = new(
        name: "Release.Notifications.PayerPaymentReceived",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The payer's «Оплату отримано» letter (#10568, DEC-337). On at staging (mail to the sink); dark in production until the owner has read the letter on staging and says so.");

    /// <summary>DEC-415 (#10646, owner 17.11): the platform operator's «Видати Pro» and «Призупинити Pro» on the subscriptions pages — one reasoned, audited action each, Admin only. It adds keys that change what a
    /// subject can do, so it merges dark; the owner flips it after staging shows a real grant (Pro to demo-collab) and the booking through the widget.</summary>
    public static readonly ReleaseFlag PlatformOperatorPro = new(
        name: "Release.Platform.OperatorPro",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The operator's «Видати Pro» / «Призупинити Pro» keys and forms (DEC-415). Dark until a real grant on staging is read through the widget; then the flag goes and the keys stay.");
    /// <summary>The author's own requests and drafts in the phone «Календар» (board MyRequestsCalendar, #8266 slices b / c, DEC-373): a hollow dot on the day of a request, the rows with the dashed chips
    /// «чекає підтвердження» / «чернетка» and the group «Без дати». It lives inside the phone calendar. It merges dark: a row that opens nothing yet
    /// (the wizard on «Перевірка» is the next slice) must not reach a person. Flipped on by the owner once the tap leads somewhere and staging shows the real request.</summary>
    public static readonly ReleaseFlag CalendarMyRequests = new(
        name: "Release.Calendar.MyRequests",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 1, 31),
        purpose: "Requests and drafts of the author in the phone «Календар» by the board MyRequestsCalendar (#8266). Dark until the tap opens the wizard on «Перевірка» and staging shows "
            + "a real request; then the flag goes.");

    /// <summary>The student's empty «Календар» (boards CalendarWeekEmptyRequest, CalendarMonthEmptyRequest, DeskCalWeekEmptyRequest, #13112): one quiet line and the quiet link «Залишити запит»
    /// instead of the large heading and the hint. It merges dark because it replaces a ratified empty state. Flipped on by the owner after the staging walk; then the flag goes.</summary>
    public static readonly ReleaseFlag CalendarQuietRequest = new(
        name: "Release.Calendar.QuietRequest",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The student's empty calendar: a quiet line and the link to the request (#13112). Dark until the owner has read it on staging; then the flag goes.");

    /// <summary>«Зберегти на наступний раз?» after a first booking with a teacher or a space: the discipline, the teacher and the space saved in one press (D52-X109, #13771).</summary>
    public static readonly ReleaseFlag BookingSaveForNextTime = new(
        name: "Release.Booking.SaveForNextTime",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The question after a first booking on the in-app sheet and on the two public booking pages (D52-X109, #13771). Dark in production until the owner says so.");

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

    /// <summary>«Перенести» as a proposal the person answers (D52-X69, #12188): the space's «Перенести» on a booked row of a person with an account offers a seat in another
    /// class and holds it until the person answers «Погодитись» or «Залишити як є» — the immediate move stays only for a client without an account. It merges dark so the
    /// whole chain (the held seat, the person's row and sheet, the money line, the lapse) is walked on staging with the real action before a real person receives a proposal.</summary>
    public static readonly ReleaseFlag BookingTransferProposal = new(
        name: "Release.Booking.TransferProposal",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The space's «Перенести» as a proposal the person confirms (#12188, D52-X69). Dark in production until it is walked on staging with the real action "
            + "(propose, agree, decline, lapse, withdraw); then the old immediate move for a person with an account goes with the flag.");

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

    /// <summary>«Наступне заняття» at the top of «Актуальне» for a student who attended a class and has nothing booked (D52-X108, #13701).</summary>
    public static readonly ReleaseFlag FeedNextClass = new(
        name: "Release.Feed.NextClass",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The next class offered after an attended one — on «Актуальне», on «Зараховано» and, as who taught it through a space, in «Мої» (D52-X108, #13701). Dark in production until the owner says so.");

    /// <summary>The hint under a class that has just ended (DEC-452, D52-K24, #13678): the next date of the same series, one press away from its booking sheet.</summary>
    public static readonly ReleaseFlag FeedWaiterHint = new(
        name: "Release.Feed.WaiterHint",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The hint after a class in «Актуальне» (#13678, boards Waiter*). Dark in production until it is verified on staging and the owner says so.");

    /// <summary>The mark in place of the «?» key (DEC-453, D52-K25, #13702): it opens «Чим допомогти?» — up to three actions from the person's own data, the help search and the article of the page.</summary>
    public static readonly ReleaseFlag HelpChoice = new(
        name: "Release.Help.Choice",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The mark as the way into help (#13702, boards WaiterKey, WaiterMenu*). Dark in production until it is verified on staging and the owner says so.");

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

    /// <summary>D52-V1 (#11042, owner 20.11): the one switch beside a person's phone and e-mail in «Безпека» shows the contact to teachers AND to the spaces where the person trains, and a space reads the
    /// account's contact under the student's own choice instead of only the phone its record carries (DEC-032). It changes what a space sees and what the switch means, so it merges dark; on at staging for the
    /// live check, on in production by the owner's word. «Попросити контакти» (D52-V3, DEC-422) rides on it: the asker's button, the send and the state of an ask — the person's answer to an ask already sent is not gated.</summary>
    public static readonly ReleaseFlag AccountSpaceContactSharing = new(
        name: "Release.Account.SpaceContactSharing",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The two switches «Бачать викладачі» / «Бачать простори» and the space reading the shared contact (D52-V1, D52-X7b, #11042). Also «Попросити контакти» for the asker (D52-V3, DEC-422). Dark until staging shows a space card reading the contact; then the flag goes.");

    /// <summary>DEC-422 item 7 (D52-V4, D52-X7b, #11042): the ONE-TIME offer to a person who closed their contact to teachers before the DEC-391 migration («Викладачі не бачать ваших контактів · Показати»). It puts a row into the
    /// «Потребує дії» of every such old account (27 on production when measured, 2026-11-23), so it merges dark and the sweep does nothing while it is off; on at staging for the live check, on in production by the owner's word.</summary>
    public static readonly ReleaseFlag AccountContactOfferOnce = new(
        name: "Release.Account.ContactOfferOnce",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 2, 28),
        purpose: "The one-time offer to show the contact to the teachers (D52-V4, DEC-422): the sweep, the row in «Потребує дії» and its sheet. Dark until staging shows the row for an old closed profile; then the flag goes.");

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

    /// <summary>Meta conversions of a space or a teacher (#13976, DEC-456): the owner connects their own dataset and token, a visitor who came by their Meta ad is asked, and a confirmed booking or a settled membership purchase is sent from the
    /// server. Built in layers: the settings, the visitor's permission, the sender, then the policy text. Dark until the policy is published and a test event with a real owner's token has been seen at Meta. On at staging for the walk; on in
    /// production by the owner's word.</summary>
    public static readonly ReleaseFlag IntegrationsAdsConversions = new(
        name: "Release.Integrations.AdsConversions",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Meta conversions of a space or a teacher: the settings sheet, the visitor's permission and the sender (#13976, DEC-456). Dark until the policy text is published and a test event with a real token has been seen at Meta.");

    /// <summary>The real air-alarm signal source (#10378, DEC-409): the platform polls the provider (alerts.in.ua first) and records the state of each region unit, which the space's alarm rule later reads. Built in layers: the adapter and the
    /// held state first, then the space's region binding and the setting «Джерело сигналу», then the Scheduling consumer, then the manual signal (the last three wait for their boards). Dark because the provider token has not been issued and nothing here
    /// has been read against the real provider. On at staging for the live check; on in production by the owner's word.</summary>
    public static readonly ReleaseFlag IntegrationsAirAlarmSource = new(
        name: "Release.Integrations.AirAlarmSource",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The real air-alarm source: the platform poll of the provider, the held region state, then the space binding and the Scheduling consumer (#10378, DEC-409). Dark until the token is issued and the poll is read against the real provider.");

    /// <summary>The confidential class (#7673, DEC-354, D49-D12, D52-X10): the leader's switch «Конфіденційне заняття» in the wizard's step 4 and the edit form — names only for the leader, a count from three for the space,
    /// no counter on the public side. The read side and the booking route are merged and need no flag: nothing can set the switch without this one. On at staging for the live check; in production only after the
    /// privacy-policy paragraph has been through the lawyer (D52-X10 Q7) and the owner says so.</summary>
    public static readonly ReleaseFlag SchedulingConfidentialClass = new(
        name: "Release.Scheduling.ConfidentialClass",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The leader's «Конфіденційне заняття» switch (#7673, D49-D12). Dark in production until the privacy-policy paragraph (D52-X10 Q7) is through the lawyer; then the flag goes.");

    /// <summary>A class takes its discipline from its leader's own list (#7669, D49-D8, DEC-353 item 7): the check in the create, edit and open handlers, refused with <c>schedule.discipline_not_own</c>. Dark everywhere until the wizard
    /// offers the leader's pills (layer 4): until then a teacher has no way to add the discipline they teach to their profile from the class form, and a class would be refused.</summary>
    public static readonly ReleaseFlag SchedulingOwnDisciplineCheck = new(
        name: "Release.Scheduling.OwnDisciplineCheck",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "A class takes its discipline from its leader's own list (#7669, D49-D8). Dark until the wizard shows the leader's pills and «+ інша» (layer 4 of the stack).");

    /// <summary>ADR-0031 (#11319, D29-K1): the person's own upcoming schedule kept on this device in IndexedDB so the installed app can show it with no connection. It stores personal data on a device that
    /// may be shared, so it merges dark: the setting «Зберігати розклад на цьому пристрої», the writer and every cleaning event are layer 1, the offline page is layer 2. The owner flips it after the
    /// cleaning events are read on a real phone.</summary>
    public static readonly ReleaseFlag PwaOfflineSnapshot = new(
        name: "Release.Pwa.OfflineSnapshot",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The offline snapshot of the person's own schedule in IndexedDB: the setting, the writer and its cleaning (layer 1), the offline page and its band (layer 2). Dark until the cleaning "
            + "events are read on a real phone; then the flag goes.");

    /// <summary>A gift of a teacher's own plan (#12603, D52-X88): the plan's «Подарунок» group, the order paid to the teacher directly, the confirmation, the activation. Its own flag, apart from
    /// <see cref="MembershipsGift"/>, so the space's path can be enabled while this one is unfinished.</summary>
    public static readonly ReleaseFlag MembershipsTeacherGift = new(
        name: "Release.Memberships.TeacherGift",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Gifts of a teacher's plan (#12603), built as a stack of layers; off everywhere until the whole path is walked.");

    /// <summary>The student's page «Викладачі» (D52-X93, #12907): the list of «Мої» by the next class with a card per teacher (layer 2), then «Обрані» and «Поруч» with their filters, the keys and the help. The page replaces
    /// «Мої викладачі» of the same route, so it stays dark until the layers are all merged and walked.</summary>
    public static readonly ReleaseFlag RelationshipsTeachersPage = new(
        name: "Release.Relationships.TeachersPage",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The student's page «Викладачі» (#12907) built as a stack of layers over «Мої викладачі»; off in production until the whole page is walked on staging, then the flag goes.");

    /// <summary>Gift memberships (D52-X39, DEC-426, #11551): the plan's group «Подарунок», the purchase «У подарунок», the activation at <c>/gift/{Code}</c>, the expiry and refund, the seller's list. Built as a stack of
    /// layers and dark until all of them are merged and walked: a switch that puts a plan on gift sale means nothing while no one can buy the gift.</summary>
    public static readonly ReleaseFlag MembershipsGift = new(
        name: "Release.Memberships.Gift",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Gift memberships (#11551, DEC-426): the plan's «Подарунок» group, the gift purchase, the activation page, the expiry and the seller's view. Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>The plan's own «Умови користування» (#10850, owner 2026-11-18): the text field of the plan form and the section of the buy page that shows it. Built as a stack of layers and dark until both are merged
    /// and walked: a field the buyer never reads, or a section no studio can fill, means nothing.</summary>
    public static readonly ReleaseFlag MembershipsPlanTerms = new(
        name: "Release.Memberships.PlanTerms",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The plan's «Умови користування» (#10850): the text on the plan form and the section of the buy page. Dark in production until both are walked on staging; then the flag goes.");

    /// <summary>A shared abonement (#13667, DEC-451): the group «Хто користується» on the plan form. Dark in production until the owner's and the member's screens are built and walked; then the flag goes.</summary>
    public static readonly ReleaseFlag MembershipsShared = new(
        name: "Release.Memberships.Shared",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "A shared abonement (#13667, DEC-451): the group «Хто користується» on the plan form, later the invite and member screens. Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>A teacher with no space sells their own abonement (#12666, DEC-417): the menu row «Мої абонементи», «Продати абонемент» on the student card, the sale awaiting the money in the
    /// teacher's «Оплати», and its redemption at a class. Built as a stack of layers and dark until all of them are merged and walked: a list of abonement kinds that nobody can sell means nothing.</summary>
    public static readonly ReleaseFlag MembershipsTeacherSales = new(
        name: "Release.Memberships.TeacherSales",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "A teacher with no space sells their own abonement (#12666, DEC-417): the menu row, the sale from the student card, accepting the money in «Оплати» and the redemption at a class. Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>The owner's reward rules (D20, DEC-248, DEC-369, D52-X45, #6274): the page «Нагороди» at <c>/admin/gamification</c>, its row in «Усе про простір → Люди», and the editor of the rules «за що → що».
    /// Built as a stack of layers and dark until the editor and the rewards of «Навчання» are merged and walked: a row that opens a list nobody can fill means nothing.</summary>
    public static readonly ReleaseFlag GamificationOwnerRules = new(
        name: "Release.Gamification.OwnerRules",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The owner's reward rules (#6274, DEC-369): the page «Нагороди», its menu row, the rule editor and the rewards of «Навчання». Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>The founder's welcome in a person's «Підтримка FlowOS» (D52-X60, D52-X60a, #12102): the student text when an account is made, the teaching text when the role of a teacher or a
    /// space appears, written by the founder's account. Dark until the whole path is walked on staging; the founder's account is configuration (<c>FounderWelcome:AccountId</c>), and without it
    /// nothing is sent even with the flag on.</summary>
    public static readonly ReleaseFlag ConversationsFounderWelcome = new(
        name: "Release.Conversations.FounderWelcome",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The founder's welcome in «Підтримка FlowOS» (#12102, D52-X60): the student text at sign-up and the teaching text at /activate or a new space. Dark in production until the path is walked on staging and the founder's account is configured; then the flag goes.");

    /// <summary>«Шукаю» kind 1 (D52-X63, D52-X63a, D52-X63e, #12147): a student asks for a class without a date, to one teacher or to «Усім викладачам» — the public form at
    /// <c>/s/{slug}/шукаю</c>, <c>/p/{slug}/шукаю</c> and <c>/шукаю</c> first, then «Мої запити», the public «Попит» and the notice on a match. Built as a stack of layers and dark until
    /// they are merged and walked: a form that sends a request no one can see, renew or be told about means nothing.</summary>
    public static readonly ReleaseFlag RelationshipsSeek = new(
        name: "Release.Relationships.Seek",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "«Шукаю» kind 1 (#12147, D52-X63): the public form, «Мої запити», the public «Попит» and the match notice. Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>«Шукаю» kind 2 (D52-X63c, D52-X63d, #12156): a space looks for a teacher — the host's «Шукати викладача» in «Попит», the teacher's «Запити просторів», the write basis
    /// «відгукнувся на запит» and the public «Простори шукають викладачів». Built as a stack of layers and dark until they are merged and walked: a request nobody can answer means nothing.</summary>
    public static readonly ReleaseFlag RelationshipsSeekTeacher = new(
        name: "Release.Relationships.SeekTeacher",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "«Шукаю» kind 2 (#12156, D52-X63c): a space's request for a teacher, its responses and the public page. Dark in production until the whole path is walked on staging; then the flag goes.");

    /// <summary>DEC-432 (#12166, D52-X63h/X63i): an account may be born keyed by a confirmed e-mail (Google, Facebook) or a Telegram id, with no phone, and the shell's hard gate
    /// holds only an account with no confirmed key. Built as a stack of layers; with the flag off every door creates a phone-keyed account and the gate asks for a phone, as before.</summary>
    public static readonly ReleaseFlag AccountKeyWithoutPhone = new(
        name: "Release.Account.KeyWithoutPhone",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Accounts without a phone (#12166, DEC-432): e-mail and Telegram keys, and the hard gate on any confirmed key. Dark in production until the new births are walked on staging; then the flag goes.");

    /// <summary>«Log In With Telegram» (#12209, DEC-432, D52-X63i): the Telegram door signs in through Telegram's OpenID Connect (Authorization Code + PKCE) instead of typed codes. With the
    /// flag off the door is the code screens, as before; with it on, `/account/telegram-signin/start` hands the browser to Telegram and `/signin-telegram` finishes the sign-in.</summary>
    public static readonly ReleaseFlag AccountTelegramOidc = new(
        name: "Release.Account.TelegramOidc",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Telegram sign-in without typed codes (#12209): OIDC + PKCE through oauth.telegram.org. Dark in production until walked on staging on both phones; then the code screens retire and the flag goes.");

    /// <summary>D52-X66 / DEC-433 (#12216): Pro lifts limits instead of blocking features — a subject without Pro takes online payments, runs a shop and embeds the
    /// widget up to a counted limit. Built as a stack of layers; with the flag off every Pro gate refuses as before.</summary>
    public static readonly ReleaseFlag PlatformProLimits = new(
        name: "Release.Platform.ProLimits",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Pro limits instead of Pro-only features (#12216, DEC-433): the monthly online-payment limit, the shop and widget limits, free provider connection. Dark in production until every layer is merged and walked on staging and the public pages are updated; then the flag goes.");

    /// <summary>DEC-316 / D37 (#7581): the table «За містами» and the SMS tile of the platform metrics page. Counts per city, never a studio.</summary>
    public static readonly ReleaseFlag PlatformMetricsByCity = new(
        name: "Release.Platform.MetricsByCity",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The metrics by city on /platform/metrics (#7581, DEC-316): spaces, the week's bookings and Pro spaces per city with a floor of 3, and the week's SMS estimate. Dark in production until it is walked on staging; then the flag goes.");

    /// <summary>D52-X1 (#11064): the monobank receipt of a payment, fetched with the payee's own token by a FlowOS route and never stored. Dark until the first live
    /// monobank payment shows when monobank has a receipt to give.</summary>
    public static readonly ReleaseFlag PaymentsProviderReceipt = new(
        name: "Release.Payments.ProviderReceipt",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The route that streams monobank's receipt of a payment (#11064). On at staging; dark in production until a live monobank payment is walked there; then the flag goes.");

    /// <summary>The consent page <c>/apps/consent</c> where a studio owner or administrator installs a third-party app (ADR-0028, #12887). It merges dark: the list of
    /// installed apps, where the access is revoked, is not drawn yet, and no read resource answers to the token.</summary>
    public static readonly ReleaseFlag DeveloperPlatformAppConsent = new(
        name: "Release.DeveloperPlatform.AppConsent",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The third-party app consent page (ADR-0028, #12887). Dark until the screen that revokes an app's access exists and the first app is admitted (#6636).");

    /// <summary>The developer console <c>/developer</c> (#13019): a developer registers, adds an app, its addresses, keys and versions. Dark until the first app is admitted (#6636).</summary>
    public static readonly ReleaseFlag DeveloperPlatformConsole = new(
        name: "Release.DeveloperPlatform.Console",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The developer console (#13019, ADR-0028). On at staging; dark in production until third-party apps open (#6636).");

    /// <summary>The studio's screen of third-party apps in «Інтеграції» (<c>/settings?active=apps</c>, #13020): the apps it installed, what each was allowed, the
    /// deliveries that ended Failed, revoking an app and reporting one. It merges dark.</summary>
    public static readonly ReleaseFlag DeveloperPlatformStudioApps = new(
        name: "Release.DeveloperPlatform.StudioApps",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The studio screen of installed third-party apps: list, one app, revoke, report (ADR-0028, #13020). Dark until the first app is admitted (#6636); then it goes together with AppConsent.");

    /// <summary>The landing's doors for a learner into the class catalogue (#13166, D51-L10 / D51-L11): «Знайти заняття» → <c>/classes/kyiv</c>, the request line under the hero
    /// buttons, and a catalogue page for each of the nine directions that the tiles lead to. It merges dark.</summary>
    public static readonly ReleaseFlag LandingClassDoors = new(
        name: "Release.Landing.ClassDoors",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Landing «Знайти заняття» to the class catalogue, the request line under the hero and the direction pages (#13166). Dark until the clicks are walked on staging.");

    /// <summary>The reminder of an ask that waits for a person's answer (#10483, DEC-267): two hours before the deadline of a substitution request, a hosting request, a class
    /// invitation or a booking transfer, the person gets one in-app notice and one e-mail. It merges dark because it sends mail and the wording is a draft the owner edits.</summary>
    public static readonly ReleaseFlag NotificationsReplyDeadlineReminder = new(
        name: "Release.Notifications.ReplyDeadlineReminder",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Remind a person of the reply-by deadline of an ask addressed to them (#10483). Layer 1: two hours before the deadline; layer 2: before the quiet hours "
            + "when the deadline falls inside them. On at staging (mail to the sink); dark in production until the owner reads the letter and says so.");

    /// <summary>The platform operator's screen of third-party apps <c>/platform/apps</c> (#13021): developers, submitted versions, misconduct reports.</summary>
    public static readonly ReleaseFlag DeveloperPlatformOperator = new(
        name: "Release.DeveloperPlatform.Operator",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "The operator screen of third-party apps (#13021). Dark until the screen is complete and walked against a live database.");

    /// <summary>The phone's one rule for actions and filters (D52-K22, #13531): below 1024 px the filter is a row of chips under the title and the dock's fourth key is the
    /// screen's primary action. One flag for every screen, so people relearn once.</summary>
    public static readonly ReleaseFlag ShellDockPrimaryAction = new(
        name: "Release.Shell.DockPrimaryAction",
        owner: "DMykhalchenko",
        removalDeadline: new DateOnly(2027, 3, 31),
        purpose: "Phone filter as a chip row and the dock's fourth key as the primary action (D52-K22, #13531). Dark until both layers are in and walked on staging.");

    public static readonly IReadOnlyList<ReleaseFlag> All = [HelpChoice, ShellDockPrimaryAction, NotificationsReplyDeadlineReminder, ReleaseNotifications, NotificationsPayerPaymentReceived, BookingEmbedWidget, SchedulingClassPlaceItem, AttendanceWalkInUnmarkedItem, SchedulingMinBookingsCancel, AttendanceStudioLessOccurrence, BookingTransferProposal, AttendanceSealedRosterCorrection, LeasingFindHall, LeasingSeekHall, NotificationsClassTermsChanged, PlatformOperatorPro, CalendarMyRequests, CalendarQuietRequest, BookingRouteByOwner, FeedSoonBanner, FeedReflectionRow, FeedWaiterHint, FeedNextClass, AccountTelegramSignIn, LandingDirections, LandingClassDoors, ClassesCatalogue, AccountReviewAccount, AccountSpaceContactSharing, IntegrationsGoogleBusinessProfile, IntegrationsGoogleMeetLink, IntegrationsPowerSchedule, IntegrationsZoom, IntegrationsAdsConversions, IntegrationsAirAlarmSource, SchedulingConfidentialClass, SchedulingOwnDisciplineCheck, AccountContactOfferOnce, PwaOfflineSnapshot, MembershipsGift, MembershipsPlanTerms, MembershipsShared, MembershipsTeacherGift, MembershipsTeacherSales, GamificationOwnerRules, ConversationsFounderWelcome, RelationshipsSeek, RelationshipsSeekTeacher, RelationshipsTeachersPage, AccountKeyWithoutPhone, AccountTelegramOidc, PlatformProLimits, PlatformMetricsByCity, PaymentsProviderReceipt, DeveloperPlatformAppConsent, DeveloperPlatformStudioApps, DeveloperPlatformConsole, DeveloperPlatformOperator, BookingSaveForNextTime];
}
