// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Feed;

internal sealed class DefaultActiveFeedStore : IActiveFeedStore
{
    private readonly FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate _releaseGate;
    private readonly StudentFeedSource _student;
    private readonly StudentCommitmentFeedSource _commitments;
    private readonly StudentQueuedFeedSource _queued;
    private readonly TrustReflectionFeedSource _reflections;
    private readonly TeacherCommitmentFeedSource _teacherCommitments;
    private readonly HostCommitmentFeedSource _hostCommitments;
    private readonly TeacherFeedSource _teacher;
    private readonly HostFeedSource _host;
    private readonly NewStudentsFeedSource _newStudents;
    private readonly SpacesFeedSource _spaces;
    private readonly PaymentsFeedSource _payments;
    private readonly TeacherPaymentsFeedSource _teacherPayments;
    private readonly EnrollmentsFeedSource _enrollments;
    private readonly NotificationsFeedSource _notifications;
    private readonly WaitlistFeedSource _waitlist;
    private readonly OrdersFeedSource _orders;
    private readonly MembershipsFeedSource _memberships;
    private readonly SlotsFeedSource _slots;
    private readonly BookingsFeedSource _bookings;
    private readonly ClientsFeedSource _clients;
    private readonly HostLeasesFeedSource _hostLeases;
    private readonly CollaborationRequestsFeedSource _collaborationRequests;
    private readonly SessionInterestFeedSource _sessionInterest;
    private readonly StudentSessionInterestFeedSource _studentSessionInterest;
    private readonly LeasedHallsFeedSource _leasedHalls;
    private readonly TrustLedgerFeedSource _trustLedger;
    private readonly DiscoveryFeedSource _discovery;
    private readonly PractitionerDiscoveryFeedSource _practitionerDiscovery;
    private readonly FlowOS.Web.Student.IStudentClient _students;
    private readonly FlowOS.Web.Admin.IStudioSettingsClient _studio;
    private readonly FollowedPeopleFeedSource _followedPeople;
    private readonly FollowedStudiosFeedSource _followedStudios;
    private readonly FollowedActorsIntentFeedSource _followedActors;
    // #3191 — the feed's booked-count enrichment resolves IBookingRepository from a FRESH child scope
    // per load (ADR-0014), never the circuit DbContext, so it cannot race the component queries on screen.
    // #3200 — the ring build's Pro-entitlement read (IProEntitlementQuery, GetGroupsAsync) now resolves
    // from a fresh scope for the same reason: injected circuit-scoped, it read the studio's subscription
    // off the circuit PlatformDbContext while the active «Актуальне» cell queried the same context, and the
    // loser's ObjectDisposedException was swallowed into an empty feed.
    // #6257 — the ring's counts: the reader's unread notifications per cell. FeedReadState opens its own
    // child scope per call (ADR-0014), so it never touches the circuit DbContext.
    private readonly IFeedReadState _readState;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DefaultActiveFeedStore> _logger;

    public DefaultActiveFeedStore(
        StudentFeedSource student,
        StudentCommitmentFeedSource commitments,
        StudentQueuedFeedSource queued,
        TrustReflectionFeedSource reflections,
        TeacherCommitmentFeedSource teacherCommitments,
        HostCommitmentFeedSource hostCommitments,
        TeacherFeedSource teacher,
        HostFeedSource host,
        NewStudentsFeedSource newStudents,
        SpacesFeedSource spaces,
        PaymentsFeedSource payments,
        TeacherPaymentsFeedSource teacherPayments,
        EnrollmentsFeedSource enrollments,
        NotificationsFeedSource notifications,
        WaitlistFeedSource waitlist,
        OrdersFeedSource orders,
        MembershipsFeedSource memberships,
        SlotsFeedSource slots,
        BookingsFeedSource bookings,
        ClientsFeedSource clients,
        HostLeasesFeedSource hostLeases,
        CollaborationRequestsFeedSource collaborationRequests,
        SessionInterestFeedSource sessionInterest,
        StudentSessionInterestFeedSource studentSessionInterest,
        LeasedHallsFeedSource leasedHalls,
        TrustLedgerFeedSource trustLedger,
        DiscoveryFeedSource discovery,
        PractitionerDiscoveryFeedSource practitionerDiscovery,
        FlowOS.Web.Student.IStudentClient students,
        FlowOS.Web.Admin.IStudioSettingsClient studio,
        FollowedPeopleFeedSource followedPeople,
        FollowedStudiosFeedSource followedStudios,
        FollowedActorsIntentFeedSource followedActors,
        IFeedReadState readState,
        IServiceScopeFactory scopeFactory,
        FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate releaseGate,
        ILogger<DefaultActiveFeedStore> logger)
    {
        _releaseGate = releaseGate;
        _student = student;
        _commitments = commitments;
        _queued = queued;
        _reflections = reflections;
        _teacherCommitments = teacherCommitments;
        _hostCommitments = hostCommitments;
        _teacher = teacher;
        _host = host;
        _newStudents = newStudents;
        _spaces = spaces;
        _payments = payments;
        _teacherPayments = teacherPayments;
        _enrollments = enrollments;
        _notifications = notifications;
        _waitlist = waitlist;
        _orders = orders;
        _memberships = memberships;
        _slots = slots;
        _bookings = bookings;
        _clients = clients;
        _hostLeases = hostLeases;
        _collaborationRequests = collaborationRequests;
        _sessionInterest = sessionInterest;
        _studentSessionInterest = studentSessionInterest;
        _leasedHalls = leasedHalls;
        _trustLedger = trustLedger;
        _discovery = discovery;
        _practitionerDiscovery = practitionerDiscovery;
        _students = students;
        _studio = studio;
        _followedPeople = followedPeople;
        _followedStudios = followedStudios;
        _followedActors = followedActors;
        _readState = readState;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // A feed source failing (a broken lens query, a missing migration, a transient DB error) must not
    // take down the whole surface it composes into. The aggregate feeds (Актуальне, the calendar) fan
    // out over several sources; each is loaded through this guard so one failure degrades that source to
    // empty and is logged, while the rest still render — your own commitments always show. Individual
    // ring-cell loads are NOT wrapped here: a dedicated lens that fails should surface its own error.
    private async Task<IReadOnlyList<IEventFeedItem>> SafeLoadAsync(
        string source, Func<Task<IReadOnlyList<IEventFeedItem>>> load)
    {
        try
        {
            return await load().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Feed source {Source} failed; degrading it to empty.", source);
            return [];
        }
    }

    // #3288 — the same protection SafeLoadAsync gives every SOURCE, for the in-memory steps between them.
    // Every query in ActualAsync was guarded and the merge was not, so the one unguarded step is what took
    // the screen down. A merge cannot degrade to empty like a source can — an empty feed is exactly the
    // failure we are avoiding — so it degrades to the input it was elaborating: fewer badges, still a feed.
    private IReadOnlyList<IEventFeedItem> SafeMerge(
        string step, Func<IReadOnlyList<IEventFeedItem>> merge, IReadOnlyList<IEventFeedItem> fallback)
    {
        try
        {
            return merge();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Feed merge {Step} failed; falling back to the unmerged items.", step);
            return fallback;
        }
    }

    public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
        => (from, to) => _student.GetAsync(actorId, from, to);

    public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetFollowedLoader(PlatformActorId actorId, TenantId? tenantId)
        => (from, to) => FollowedClassesAsync(actorId, tenantId, from, to);

    // Both legs read the one follow edge through the sources «Обране» uses, so their public rules and blocks apply; a class reachable by both edges shows once. A source that
    // fails degrades to nothing (SafeLoadAsync) — the same law every other source follows.
    private async Task<IReadOnlyList<IEventFeedItem>> FollowedClassesAsync(PlatformActorId actorId, TenantId? tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        var people = await SafeLoadAsync("calendar:followed-people", () => FollowedActorsIntentAsync(actorId, tenantId, from, to)).ConfigureAwait(false);
        var studios = await SafeLoadAsync("calendar:followed-studios", () => FollowedStudiosAsync(actorId, tenantId, from, to)).ConfigureAwait(false);
        return MergeFollowed(people, studios);
    }

    // The two legs merged by class and stamped Following — the role the calendar's «Стежу» keys on. Only the discovery DTO carries a role; any other shape passes through unstamped.
    internal static IReadOnlyList<IEventFeedItem> MergeFollowed(IEnumerable<IEventFeedItem> people, IEnumerable<IEventFeedItem> studios) =>
        [.. WithSource(people, CalendarEventSource.FollowedTeacher)
            .Concat(WithSource(studios, CalendarEventSource.FollowedStudio))
            .DistinctBy(i => i.Id)
            .Select(i => i is DiscoverySlotFeedItemDto d ? d with { Role = CalendarEventRole.Following } : i)];

    // The calendar shows ALL of an actor's events over time — the union of every time-axis event feed
    // they own (bookings as a student + classes they teach + studio events they host), not just the
    // consumer feed. Without this the calendar used GetLoader (student-only), so a teacher/host's own
    // created events never appeared on it (#1985).
    public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        => (from, to) => AggregateAsync(actorId, tenantId, roles, from, to);

    private async Task<IReadOnlyList<IEventFeedItem>> AggregateAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles, DateTimeOffset from, DateTimeOffset to)
    {
        var seen = new HashSet<Guid>();
        var all = new List<IEventFeedItem>();
        // The "actual" group's descriptor Role is always FeedRole.Student (FeedGroupPolicy.Resolve) even
        // when ActualLoader below resolved its loader to the Teacher/Host commitments source — the two
        // are different things (identity vs. resolved content). Resolve the real facet once so the
        // student-only stripping below only fires when the group's content genuinely IS the tracked-merge
        // ActualAsync source (#2321 — a prior version checked group.Role instead, which is always Student
        // for this group's *identity* and silently discarded the teacher's/host's own commitments every
        // time, since TeacherCommitmentFeedSource/HostCommitmentFeedSource have no tracked content to strip).
        var actualFacet = ResolveActualFacet(roles, tenantId.HasValue);
        foreach (var group in await GetGroupsAsync(actorId, tenantId, roles).ConfigureAwait(false))
        {
            // The calendar shows only the actor's OWN time-axis events — an ALLOWLIST of the three event
            // groups (IsCalendarEventRole), not a denylist of everything else. It used to be a denylist,
            // and that is exactly how «Практики» leaked onto the calendar (#2937): a new person-cell role
            // (FeedRole.Practitioners) was added without also being excluded. Its row leads with the
            // practitioner's soonest class (title/time/fill-dots, #2696) so it masqueraded as an event at
            // that time, but its Id is the practitioner's actor id — not a slot id — so clicking it opened
            // EventDetail by SlotId=actorId and got «event not found». A person, a payment, a document or a
            // relationship is not an event at an instant; an allowlist keeps the next such cell off too.
            if (!IsCalendarEventRole(group.Role))
                continue;
            // The calendar of a student is their OWN relations to classes — bookings, the queue, what they lead or own — and nothing they merely follow (owner 2026-10-22, 22m): the followed
            // people's and spaces' classes come back only through the filter value «Роль · Стежу», off by default, which reads GetFollowedLoader. (They showed here, as the followed OPEN
            // slots of #5943, until #8308.)
            var loader = group.Id == FeedGroupPolicy.ActualId ? ActualLoader(actorId, tenantId, actualFacet) : group.Loader;
            // Guard each contributing feed so one failing source doesn't blank the whole calendar.
            // Use the resolved actualFacet (not group.Role) for the "actual" group: group.Role is always
            // FeedRole.Student for that id's descriptor identity, but the bound loader may be Teacher/Host
            // commitments — the tag must reflect what's actually loading (#2321).
            var tag = group.Id == FeedGroupPolicy.ActualId ? actualFacet : group.Role;
            foreach (var item in WithRole(await SafeLoadAsync($"calendar:{tag}", () => loader(from, to)).ConfigureAwait(false), tag))
                if (seen.Add(item.Id))
                    all.Add(item);
        }

        // Each role sees its own projection (#7193, owner ruling 2026-10-08): a Teacher or Host calendar holds
        // only what that role runs, never the account's student-role events. #7143 had added the student
        // bookings to the Teacher/Host calendar on the reading that the calendar is one grid across every
        // facet; that reading is withdrawn, so «Актуальне»'s facet-scoped loader is the whole answer.
        return all;
    }

    public async Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
    {
        var groups = new List<FeedGroup>();

        // Resolve once so every use in this call shares one derivation of the facet (#2321 follow-up).
        var actualFacet = ResolveActualFacet(roles, tenantId.HasValue);

        // #3181 — the studio's Pro entitlement, resolved once per ring build. A Pro-capability cell
        // (Shop's «Товари»/«Замовлення», Gamification's «Досягнення» #3182) is only ADDED for a Pro tenant,
        // so a non-Pro one has no cell and therefore no nav tab — absent, not an empty tab. A tenantless
        // caller is never Pro-scoped here (the cells are tenant-scoped anyway).
        // #3200 — resolve the entitlement query from a FRESH child scope, never the circuit-injected one:
        // this ring build runs concurrently with the active cell's load (FeedPage kicks OnFacetChanged's
        // ReloadForFacetAsync fire-and-forget alongside the lifecycle reload), and both touched the circuit
        // PlatformDbContext. A tenantless caller is never Pro-scoped, so the scope is opened only when needed.
        bool isProSubject = false;
        if (tenantId.HasValue)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var entitlements = scope.ServiceProvider.GetRequiredService<IProEntitlementQuery>();
            isProSubject = await entitlements.IsProAsync(tenantId.Value, CancellationToken.None).ConfigureAwait(false);
        }

        // §6a-subview (#6267): a cell with sub-views is bound view by view — each sub-view descriptor carries
        // its own Role, so the switch below binds it exactly as it would a cell, guards included — and the
        // bound views are folded back under their parent once the switch is done.
        var resolved = FeedGroupPolicy.Resolve(roles);
        foreach (var d in resolved.SelectMany(r => r.SubViews is { Count: > 0 } views ? views : [r]))
        {
            switch (d.Role)
            {
                case FeedRole.Student:
                    // «Актуальне» is role-scoped by the ACTIVE facet (#2100): ResolveRoles adds only the
                    // active facet's role, so the presence of Host/Teacher tells us the facet. Practitioner
                    // facets show their OWN commitments (led classes / studio events), never student bookings.
                    groups.Add(Bind(d, ActualLoader(actorId, tenantId, actualFacet)));
                    break;
                // #7315 — the one-line class row says «5/12» for a class (D13-R3), so the schedule cells carry the booked count the way «Актуальне» does (#3191); a count
                // failure degrades to the un-enriched list, never to a blank cell.
                case FeedRole.Teacher:
                    groups.Add(Bind(d, async (from, to) => await EnrichForClassRowAsync(await _teacher.GetAsync(actorId, from, to).ConfigureAwait(false)).ConfigureAwait(false)));
                    break;
                case FeedRole.Spaces:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("spaces", () => _spaces.GetAsync(actorId, from, to))));
                    break;
                case FeedRole.Host when tenantId.HasValue:
                    groups.Add(Bind(d, async (from, to) => await EnrichForClassRowAsync(await _host.GetAsync(tenantId.Value, from, to).ConfigureAwait(false)).ConfigureAwait(false)));
                    break;
                // HOST: tenant-scoped (IHostPaymentClient) — the studio's own money, unchanged.
                // No tenant context → the descriptor from Resolve() simply gets no bound group, same
                // silent-drop the Host case above already has when its own guard fails.
                case FeedRole.Payments when actualFacet == FeedRole.Host && tenantId.HasValue:
                    // #2479 — the window is REAL here now: «Оплати» is a span of the tenant's payments
                    // (pending above «зараз», settled history below), narrowed by date rather than paged
                    // as an unbounded table (page-canon §6, the date-window law). It used to ignore the
                    // window because the source returned pending payments only.
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("payments", () => _payments.GetAsync(tenantId.Value, from, to, CancellationToken.None))));
                    break;
                // TEACHER (#6293) — the practitioner's OWN money (ITeacherPaymentClient, payee-scoped),
                // deliberately NO tenant guard: the whole point is a hoteling teacher's rows span every
                // studio they've taught at, not the one (if any) named by this page's ambient tenantId.
                // Owner ruling on #6273 Q5 — «Оплати» stays on both facets, but whose money it shows is
                // decided by the worn facet, the same split «Сторінки» got in #5013.
                case FeedRole.Payments when actualFacet == FeedRole.Teacher:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("payments", () => _teacherPayments.GetAsync(actorId.Value, from, to, CancellationToken.None))));
                    break;
                // «Досягнення» has no case: FeedGroupPolicy.Resolve emits no descriptor for it until the
                // gamification model of #6274 lands (#6945); AchievementsFeedSource stays registered for then.
                // «Сторінки» and «Шляхи» have no case: both catalogues moved OUT of the feed into the
                // settings tree (#6954, epic #6941 — an offering lives in settings, an event stays in the
                // feed). Викладач → Сторінки/Плани навчання and Простір → Сторінки студії read their
                // clients directly now (ContentPagesSettingsBody / LearningPathsSettingsBody). Enrollments
                // (the student's records of enrolment) stay in the feed, below.
                // «Навчання» (#5246) — the student's own mirror of «Шляхи» above, read from the other end:
                // cross-tenant, ACTOR-scoped with no tenant guard, «Запити»/«Оренда приміщень»'s reason — a
                // dependent teacher with no tenant of their own still wears the student facet and still
                // has enrollments to show. Window params unused: an enrollment carries EnrolledAt/
                // CompletedAt but no instant that means "this happens now" (docs/ui/pages/me/feed/spec.md
                // → «Навчання»); the STATUS axis, not a date range, bounds this cell.
                case FeedRole.Enrollments:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("enrollments", () => _enrollments.GetAsync(actorId, CancellationToken.None))));
                    break;
                // «Товари» (FeedRole.Products) RETIRED as a feed cell by #6956 — no descriptor is emitted and the
                // catalogue lives in the `shop` settings category now (FeedGroupPolicy.TryResolveCatalogSettingsRedirect).
                // «Замовлення» below STAYS a Pro-gated feed cell.
                // A real window here (#2514): a notification IS an event — it was requested at an instant —
                // so unlike products this cell has a clock to bound it by.
                case FeedRole.Notifications when tenantId.HasValue:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("notifications", () => _notifications.GetAsync(tenantId.Value, from, to, CancellationToken.None))));
                    break;
                // #6294 — «Черга» and «Бронювання» below answer WHOSE bookings by the worn facet, the «Сторінки»
                // split (#5013): Host reads the studio's, Teacher the classes the teacher owns or leads — with
                // no tenant guard, because a teacher running venue-less classes has no tenant and is exactly
                // who needs the cell. Before this the Teacher copy was the studio query and bound only for a
                // studio owner.
                case FeedRole.Waitlist when actualFacet == FeedRole.Host && tenantId.HasValue:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("waitlist", () => _waitlist.GetAsync(tenantId.Value, from, to, CancellationToken.None))));
                    break;
                case FeedRole.Waitlist when actualFacet == FeedRole.Teacher:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("waitlist", () => _waitlist.GetForTeacherAsync(actorId, from, to, CancellationToken.None))));
                    break;
                // #3181 — «Замовлення» is Shop too: absent for a non-Pro studio (same gate as «Товари»).
                case FeedRole.Orders when tenantId.HasValue && isProSubject:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("orders", () => _orders.GetAsync(tenantId.Value, from, to, CancellationToken.None))));
                    break;
                case FeedRole.Memberships when tenantId.HasValue:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("memberships", () => _memberships.GetAsync(tenantId.Value, from, to, CancellationToken.None))));
                    break;
                // #6269 — the «Чернетки»/«Усі» sub-views of «Розклад» (the retired «Заняття» cell). One source;
                // «Чернетки» is the same read narrowed to Draft, the status visible nowhere else.
                case FeedRole.Slots when tenantId.HasValue:
                    var draftsOnly = d.ViewId == FeedGroupPolicy.ViewDrafts;
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("slots", () => _slots.GetAsync(tenantId.Value, from, to, CancellationToken.None, draftsOnly))));
                    break;
                case FeedRole.Bookings when actualFacet == FeedRole.Host && tenantId.HasValue:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("bookings", () => _bookings.GetAsync(tenantId.Value, from, to, CancellationToken.None))));
                    break;
                case FeedRole.Bookings when actualFacet == FeedRole.Teacher:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("bookings", () => _bookings.GetForTeacherAsync(actorId, from, to, CancellationToken.None))));
                    break;
                case FeedRole.Clients when tenantId.HasValue:
                    // #6596 — «Активні» (the default sub-view) hides deactivated and blocked clients; «Усі» shows them.
                    var activeOnly = d.ViewId != FeedGroupPolicy.ViewAll;
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("clients", () => _clients.GetAsync(tenantId.Value, from, to, CancellationToken.None, activeOnly))));
                    break;
                // Window params unused — a lease carries a SPAN, not an instant, so there is no axis to
                // bound this cell by; the venue's whole (small) set loads and the feed's search filters
                // it (#4646, page-canon §6). Tenant-scoped, same guard as the cells above.
                case FeedRole.HostLeases when tenantId.HasValue:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("host-leases", () => _hostLeases.GetAsync(tenantId.Value, CancellationToken.None))));
                    break;
                // Window params unused — a request carries the instant it was SENT, not a span to bound
                // by, so the practitioner's whole (small) set loads and the feed's search filters it
                // (#5655, the «Оренда» shape). ACTOR-scoped, not tenant-scoped, unlike every cell above:
                // a practitioner asking studios for space is acting as a person, and a dependent teacher
                // with no tenant of their own is exactly who most needs this cell — so there is
                // deliberately no tenantId guard here.
                case FeedRole.CollaborationRequests:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("studio-relations-sent", () => _collaborationRequests.GetAsync(actorId, CancellationToken.None))));
                    break;
                // Window params unused, for «Оренда»'s reason: a lease carries a SPAN, not an instant, so
                // there is no axis to bound this cell by. ACTOR-scoped with NO tenant guard (#5953), like
                // «Запити» directly above and unlike the studio's own «Оренда» — the practitioner who must
                // answer an offer is acting as a person, and a dependent teacher with no tenant is exactly
                // who most needs to be told the offer exists.
                // «Інтерес» (#6236): the students' session-interest signals addressed to this practitioner.
                // Window params unused — the query returns the practitioner's whole (small) Open set. ACTOR-
                // scoped with NO tenant guard, like the two cells above: the request is platform-owned
                // (DEC-011 (only its InstructorAssignment part is DEC-031's)), so a teacher with no studio is exactly who must be able to read it.
                case FeedRole.SessionInterest:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("bookings-interest", () => _sessionInterest.GetAsync(actorId, CancellationToken.None))));
                    break;
                // «Інтерес» on the student's «Обране» (#6237): this student's own requests, every status. Window
                // params unused. ACTOR-scoped with NO tenant guard — a student has no tenant, and the request is
                // platform-owned (DEC-011).
                case FeedRole.StudentInterest:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("favorites-interest", () => _studentSessionInterest.GetAsync(actorId, CancellationToken.None))));
                    break;
                case FeedRole.LeasedHalls:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("studio-relations-leases", () => _leasedHalls.GetAsync(actorId, CancellationToken.None))));
                    break;
                // «Довіра» (#6948). ACTOR-scoped with NO tenant guard — the ledger belongs to the person, and a
                // dependent teacher with no studio is exactly who has one. «Підсумок» takes no window (a
                // direction per role is not a span); «Історія актів» does, so the period scope applies to it.
                case FeedRole.Trust:
                    groups.Add(Bind(d, (_, _) => SafeLoadAsync("trust-summary", () => _trustLedger.GetSummaryAsync(actorId, CancellationToken.None))));
                    break;
                case FeedRole.TrustHistory:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("trust-history", () => _trustLedger.GetHistoryAsync(actorId, from, to, CancellationToken.None))));
                    break;
                case FeedRole.NewStudents:
                    // Window params unused — relationship feed is not time-windowed.
                    groups.Add(Bind(d, (_, _) => _newStudents.GetAsync(actorId, CancellationToken.None)));
                    break;
                case FeedRole.Discover:
                    groups.Add(Bind(d, (from, to) => DiscoveryAsync(actorId, from, to)));
                    break;
                case FeedRole.Practitioners when tenantId.HasValue:
                    groups.Add(Bind(d, (from, to) => SafeLoadAsync("practitioners", () => PractitionersAsync(tenantId.Value, from, to))));
                    break;
                case FeedRole.Favorites:
                    groups.Add(Bind(d, (from, to) => FavoritesAsync(actorId, tenantId, from, to)));
                    break;
                    // #3183's show-but-gate «Розблокувати Pro» affordance was retired as a ring cell by #6490
                    // (moved to FlowAccountMenu) — no FeedRole.ProUpgrade case here any more.
            }
        }

        // Lay the ring out on the cells that ACTUALLY EXIST. Resolve's own arrangement is over every
        // descriptor the FACET could carry, and the switch above has just dropped the ones whose tenant
        // or Pro guard failed — so deciding the layout there decides it on a set this actor will never
        // see. Concretely (#4800 review): a dependent teacher with no tenant resolves 17 descriptors and
        // is bound 6 groups, and a 6-cell ring would have come out two-level, putting «Обране» a descent
        // away — through the very threshold that exists to stop that.
        groups = FoldSubViews(groups, resolved);

        return [.. FeedGroupPolicy.Arrange([.. groups.Select(g => g.Id)], roles).Select(id => groups.First(g => g.Id == id))];
    }

    // The counts §6a's badge renders (#6257, owner rulings 2026-09-25): per cell, the UNREAD notifications
    // that belong to it — the bell's own rows, placed on the cell their card deep-links to
    // (FeedNotificationCells). A cell with none is absent from the map and shows no badge. It replaced the
    // state counts (queued waitlist, proposed leases, unsettled money, rent due) of #5942/#5952/#5953: a state
    // count is one nothing the reader does on screen can move, which was the whole of #6257's report.
    //
    // No cell is LOADED: one read of the reader's unread notifications serves every cell. A failed read
    // degrades to NO badge, never to a zero — the same law SafeLoadAsync applies to content, because a wrong
    // number is worse than an absent one: nothing on the cell says it is stale.
    public async Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds)
    {
        try
        {
            return await _readState.GetCountsAsync(actorId, tenantId, groupIds, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ring counts failed; the ring shows no counts.");
            return new Dictionary<string, int?>();
        }
    }

    // «Практики» (#2543) — the studio's own Discover: the practitioners whose practices IT welcomes.
    // Scoped by the STUDIO's disciplines, not the viewer's: a host looking for a teacher is asking "who
    // fits my studio", not "who fits me". Same relationship-feed law as the student's Discover — people,
    // not events; relevance, not the clock.
    //
    // A studio that has declared nothing welcomes nothing HERE, deliberately: with no declaration there is
    // no question to answer, and returning every practitioner on the platform would be a directory, not
    // discovery. The old page said the same thing in its own way — it refused to search and sent the host
    // to settings.
    private async Task<IReadOnlyList<IEventFeedItem>> PractitionersAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        var welcomed = await _studio.GetDisciplinesWelcomedAsync(tenantId, CancellationToken.None).ConfigureAwait(false);
        return await _practitionerDiscovery
            .GetAsync(welcomed, from, to, CancellationToken.None, studioTenantId: tenantId)
            .ConfigureAwait(false);
    }

    // Discover, projected by PERSON (#2519, page-canon §6c A) — not by slot. A practitioner with five
    // open classes was five rows; one with none did not exist at all, however exactly they matched. The
    // student's disciplines are the HARD filter (#2500): before that, the onboarding gate forced every
    // student to choose their practices and discovery then ignored the choice entirely.
    //
    // A practitioner facet has no student profile and so no disciplines — and an unfiltered person-feed
    // would be "every practitioner on the platform", which is not discovery, it is a directory. They get
    // nothing here rather than everything; the cell belongs to the student facet.
    private async Task<IReadOnlyList<IEventFeedItem>> DiscoveryAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        var profile = await _students.GetOwnProfileAsync(actorId, CancellationToken.None).ConfigureAwait(false);
        if (profile is null) return [];

        return await _practitionerDiscovery
            .GetAsync(profile.DisciplinePreferences, from, to, CancellationToken.None)
            .ConfigureAwait(false);
    }

    // Picks «Актуальне»'s content for the active facet (#2100). Host → the studio's own events; Teacher
    // → the teacher's own led classes; otherwise the student's own bookings ∪ tracked. The caller
    // pre-resolves actualFacet via ResolveActualFacet. Practitioner-facet
    // sources are guarded so a failure degrades to empty rather than blanking the surface (SafeLoadAsync).
    private Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> ActualLoader(
        PlatformActorId actorId, TenantId? tenantId, FeedRole actualFacet)
        => actualFacet switch
        {
            // #8163 — the host's and the teacher's commitments are the same classes the schedule cells list, so the class row says the same for them: the booked count (and the queue) is
            // filled here as it is in those cells, while `Release.Feed.ClassRow` is on. Without it the row of a class in «Актуальне» and in the calendar had no «5/12», no «Повно».
            FeedRole.Host => async (from, to) => await EnrichForClassRowAsync(DropEnded(from, await SafeLoadAsync("actual:host-commitments", () => _hostCommitments.GetAsync(tenantId!.Value, from, to)).ConfigureAwait(false))).ConfigureAwait(false),
            FeedRole.Teacher => async (from, to) => await EnrichForClassRowAsync(DropEnded(from, await SafeLoadAsync("actual:teacher-commitments", () => _teacherCommitments.GetAsync(actorId, from, to)).ConfigureAwait(false))).ConfigureAwait(false),
            _ => async (from, to) => DropEnded(from, await ActualAsync(actorId, tenantId, from, to).ConfigureAwait(false)),
        };

    // #6833 — the feed's window opens ActualInProgressLookback back so a class running now is loaded; this drops
    // what has already ended. A pending-reflection row is exempt: it is an open action, not an event record,
    // and its time is when the class sealed. The calendar's windows are not the feed's, so they pass untouched.
    internal static IReadOnlyList<IEventFeedItem> DropEnded(DateTimeOffset from, IReadOnlyList<IEventFeedItem> items)
    {
        if (!FeedWindowPolicy.IsFeedWindow(from))
            return items;

        var now = DateTimeOffset.UtcNow;
        return [.. items.Where(i => i.Kind == FeedItemKind.Trust || i.EndUtc > now)];
    }

    // Which role «Актуальне» is scoped to for the active facet (#2100). ResolveRoles adds only the active
    // facet's role, so Host/Teacher presence identifies it; Host needs a tenant context (else falls back
    // to the student aggregate). Pure — extracted for direct test.
    internal static FeedRole ResolveActualFacet(IReadOnlyCollection<string> roles, bool hasTenant)
    {
        if (roles.Contains(FlowOSRoles.Host) && hasTenant)
            return FeedRole.Host;
        if (roles.Contains(FlowOSRoles.Teacher))
            return FeedRole.Teacher;
        return FeedRole.Student;
    }

    // The calendar/day-panel surfaces ONLY the actor's own time-axis events, which are exactly the three
    // event groups: «Актуальне» commitments (the Student-facet id, resolved to the active facet's own
    // commitments), the Teacher «Розклад» lens and the Host «Студія» lens. An ALLOWLIST, so a new
    // non-event cell cannot leak onto the calendar the way «Практики» (FeedRole.Practitioners) did (#2937).
    // Pure — extracted for direct test; the exhaustive test guards the whole class, not just Practitioners.
    internal static bool IsCalendarEventRole(FeedRole role) =>
        role is FeedRole.Student or FeedRole.Teacher or FeedRole.Host;

    // «Актуальне» (#2061) — «свої і відстежувані»: the commitment aggregate. The student's OWN bookings
    // (past + future confirmed commitments) ∪ everything they TRACK — the followed teachers' AND followed
    // studios' UPCOMING open slots. The own-bookings half is what gives Актуальне a real past week below
    // «зараз» — the scroll-back that is «Історія»; the tracked half is forward-only (you don't track a
    // past open slot). A tracked slot the student has also booked keeps its richer tracked projection
    // (instructor, capacity) but gains the booked badge; own bookings with no tracked twin come through
    // as-is (studio-only until the booking read-model carries instructor — #2061 follow-up).
    //
    // #8249 (owner 2026-10-21, board ActualStudent): the FEED's «Актуальне» of a student is only their own
    // commitments — bookings (`записано`, `у черзі`, `оплатіть`) and «Потребує дії». The tracked half stays in
    // «Обране», never beside a booking: a series of a followed teacher put every class of it, with a seats counter, in
    // the feed of whoever booked one. #8308 (owner 2026-10-22, 22m): the calendar reads this same loader and so shows
    // the same — the student's own relations only. What is kept of the tracked leg is only the booked twin, whose richer
    // projection (instructor, capacity) it still wants.
    private async Task<IReadOnlyList<IEventFeedItem>> ActualAsync(PlatformActorId actorId, TenantId? tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        var studentCommitments = await SafeLoadAsync("actual:commitments", () => _commitments.GetAsync(actorId, from, to)).ConfigureAwait(false);

        // #6520 — a practitioner creating venue-less classes (DEC-107, /practitioner/events/new) may
        // never explicitly switch to the Teacher facet: `ActualLoader` only reaches `_teacherCommitments`
        // when `roles` already names Teacher as the ACTIVE facet (ResolveActualFacet), so a class owned
        // via SlotOwner.Practitioner while the person is simply browsing as Student used to have no path
        // to this cell at all — created, persisted, and then unreachable from either /me/feed or /calendar
        // (both read «Актуальне» through this same loader). `_teacherCommitments` already resolves owned-
        // or-led slots (post-#6520), so reusing it here costs one guarded, near-always-empty query for
        // every other student and closes the gap for the one who owns something.
        var ownedSlots = await SafeLoadAsync("actual:owned-practitioner-slots", () => _teacherCommitments.GetAsync(actorId, from, to)).ConfigureAwait(false);
        var commitments = MergeOwnedSlots(studentCommitments, ownedSlots);

        // #8147 — the classes the person WAITS for, as their own rows («у черзі · N»). Only the class row speaks of them, so the read happens only while `Release.Feed.ClassRow`
        // is on; a failed read is no rows, never no feed (SafeLoadAsync).
        if (_releaseGate.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.FeedClassRow))
        {
            var queued = await SafeLoadAsync("actual:queued", () => _queued.GetAsync(actorId, from, to)).ConfigureAwait(false);
            commitments = [.. commitments, .. queued];
        }

        // Tracked open slots are forward-only — clamp their window start to «зараз» so stale past-week
        // open slots of followed teachers/studios never leak into Актуальне's own-attended past half.
        // Each tracked lens is guarded: a failing follow query (e.g. a missing edges table) must not
        // take Актуальне down with it — your own commitments still render.
        var trackedFrom = from < DateTimeOffset.UtcNow && !FeedWindowPolicy.IsFeedWindow(from) ? DateTimeOffset.UtcNow : from;
        var nearestOnly = FeedWindowPolicy.IsFeedWindow(from);
        var trackedTeachers = await SafeLoadAsync("actual:followed-teachers", () => _student.GetAsync(actorId, trackedFrom, to)).ConfigureAwait(false);
        var trackedStudios = await SafeLoadAsync("actual:followed-studios", () => FollowedStudiosAsync(actorId, tenantId, trackedFrom, to)).ConfigureAwait(false);
        // Generalized actor-follow leg (#2188, FollowEdge) — additive to the student→teacher/studio legs
        // above; MergeActual dedups by slot so a followee reachable via both edges never double-renders.
        var trackedFollowed = await SafeLoadAsync("actual:followed-actors", () => FollowedActorsIntentAsync(actorId, tenantId, trackedFrom, to)).ConfigureAwait(false);
        // #6962 — the leg a tracked row came from is the only place its source is known; stamped here so the
        // calendar colour-codes it and the student can hide it. A booked twin becomes Own in MergeActual.
        IReadOnlyList<IEventFeedItem> tracked =
        [
            .. WithSource(trackedTeachers, CalendarEventSource.FollowedTeacher),
            .. WithSource(trackedStudios, CalendarEventSource.FollowedStudio),
            .. WithSource(trackedFollowed, CalendarEventSource.FollowedTeacher),
        ];
        var merged = SafeMerge("actual:merge", () => MergeOwnWithBookedTwins(commitments, tracked), commitments);

        // The door to the trust form (#2601). Guarded like every other leg: if the reflection read fails,
        // the feed still renders — a missing question is better than a blank feed.
        // #6833 — the feed's window has no past half, but a pending reflection is an open action sealed up to
        // 48h ago: it keeps its own lookback instead of being cut with the past.
        var reflectionFrom = nearestOnly ? DateTimeOffset.UtcNow - ActOccurrence.ReflectionWindow : from;
        var reflections = await SafeLoadAsync("actual:reflections", () => _reflections.GetAsync(actorId, reflectionFrom, to)).ConfigureAwait(false);
        return await EnrichBookedCountsAsync(
            SafeMerge("actual:reflections-merge", () => MergeReflections(merged, reflections), merged)).ConfigureAwait(false);
    }

    // #7315 — only the class row says «5/12», so while `Release.Feed.ClassRow` is off the schedule cells load exactly what they loaded (no extra query, no filled capacity
    // dots on the old card) — the flag merges dark.
    private Task<IReadOnlyList<IEventFeedItem>> EnrichForClassRowAsync(IReadOnlyList<IEventFeedItem> feed) =>
        _releaseGate.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.FeedClassRow)
            ? EnrichQueuesAsync(EnrichBookedCountsAsync(feed))
            : Task.FromResult(feed);

    // #3191 — «Актуальне» slot cards showed only «N місць» (total capacity) and never «X of N booked»,
    // because CapacityBooked is null on every source EXCEPT Discover, so booking a (tracked) class changed
    // nothing on its row. The booked count has no single projection chokepoint (it lives across several
    // heterogeneous feed DTOs), so it is filled HERE, once, on the merged list: batch-count confirmed
    // bookings for the capacity-bearing slots and re-project them. FeedPage already reloads «Актуальне» on
    // a booking change (OnBookingChanged → ReloadActiveAsync), so the count is fresh per load and updates
    // the moment you book. Guarded: a count failure degrades to the un-enriched feed (a total-only card is
    // better than a blank one), never throws.
    private async Task<IReadOnlyList<IEventFeedItem>> EnrichBookedCountsAsync(IReadOnlyList<IEventFeedItem> feed)
    {
        var slotIds = feed.SelectMany(BookableSlotId).Distinct().ToList();
        if (slotIds.Count == 0)
            return feed;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
            var counts = await bookings.CountConfirmedForSlotsAsync(slotIds, CancellationToken.None).ConfigureAwait(false);
            return ApplyBookedCounts(feed, counts.ToDictionary(kv => kv.Key.Value, kv => kv.Value));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Feed booked-count enrichment failed; rendering total-only capacities.");
            return feed;
        }
    }

    // #8141 — «+N» on a full class: how many people wait for a place, from the waitlist Booking owns, in ONE batched read for the whole cell. Only the host and teacher
    // cells call it (their slots are already scoped to the viewer, which is what GetBySlotIdsAsync requires). A read that fails degrades to the row without the number.
    private async Task<IReadOnlyList<IEventFeedItem>> EnrichQueuesAsync(Task<IReadOnlyList<IEventFeedItem>> loaded)
    {
        var feed = await loaded.ConfigureAwait(false);
        // Only a FULL class has a queue worth a mark (D13-R4: «+N» beside «Повно»), so only those slots are read — the booked counts it follows have just been stamped.
        var slotIds = feed.OfType<FeedEventItemDto>().Where(IsFull).Select(d => new SlotId(d.SlotId)).Distinct().ToList();
        if (slotIds.Count == 0)
            return feed;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var waitlist = scope.ServiceProvider.GetRequiredService<IWaitlistRepository>();
            var entries = await waitlist.GetBySlotIdsAsync(slotIds, CancellationToken.None).ConfigureAwait(false);
            return ApplyQueueCounts(feed, entries
                .Where(e => e.Status == Modules.Booking.Domain.Entities.WaitlistStatus.Queued)
                .GroupBy(e => e.SlotId.Value)
                .ToDictionary(g => g.Key, g => g.Count()));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Feed queue-count enrichment failed; rendering rows without the queue mark.");
            return feed;
        }
    }

    internal static IReadOnlyList<IEventFeedItem> ApplyQueueCounts(IReadOnlyList<IEventFeedItem> feed, IReadOnlyDictionary<Guid, int> queuedBySlot) =>
        [.. feed.Select(i => i is FeedEventItemDto d && IsFull(d) ? d with { QueueCount = queuedBySlot.GetValueOrDefault(d.SlotId) } : i)];

    private static bool IsFull(FeedEventItemDto d) => d.CapacityTotal > 0 && d.CapacityBooked >= d.CapacityTotal;

    // The slot a capacity-bearing card counts against. Only the two slot DTOs that carry a real capacity
    // qualify; an own-booking row has CapacityTotal == 0 (its read-model holds no capacity), so FlowCard
    // cannot show a count for it anyway (a separate read-model gap, #3191 notes) and it is skipped here.
    private static IEnumerable<SlotId> BookableSlotId(IEventFeedItem item) => item switch
    {
        FeedEventItemDto d when d.CapacityTotal > 0 => [new SlotId(d.SlotId)],
        StudentFeedItemDto d when d.CapacityTotal > 0 => [new SlotId(d.SlotId)],
        _ => [],
    };

    // Pure re-projection (extracted for a DB-free unit test, #3191): stamp each capacity-bearing slot card
    // with its confirmed-booking count; a slot with no confirmed booking is absent from the map and reads
    // as 0 booked (still shown as «0 of N», which is the truth). Every non-slot item passes through as-is.
    internal static IReadOnlyList<IEventFeedItem> ApplyBookedCounts(
        IReadOnlyList<IEventFeedItem> feed, IReadOnlyDictionary<Guid, int> bookedBySlot) =>
        [.. feed.Select(i => i switch
        {
            FeedEventItemDto d when d.CapacityTotal > 0 => d with { CapacityBooked = bookedBySlot.GetValueOrDefault(d.SlotId) },
            StudentFeedItemDto d when d.CapacityTotal > 0 => d with { CapacityBooked = bookedBySlot.GetValueOrDefault(d.SlotId) },
            _ => i,
        })];

    // A class you attended shows ONCE. While its act still wants your reflection, the row for that class
    // IS the question — it supersedes the plain attended-booking row rather than sitting next to it, so
    // the feed never shows the same class twice with two different things to say about it. When the 24h
    // window closes (or you answer), the reflection row is simply not returned and the ordinary history
    // row takes its place back. Keyed on SLOT, deliberately: the reflection item's own Id is the
    // occurrence, and the booking row's is the slot — the same class, named by two different aggregates.
    internal static IReadOnlyList<IEventFeedItem> MergeReflections(
        IReadOnlyList<IEventFeedItem> feed, IReadOnlyList<IEventFeedItem> reflections)
    {
        var supersededSlots = reflections.OfType<TrustReflectionFeedItem>().Select(r => r.SlotId).ToHashSet();
        return [.. feed.Where(i => !supersededSlots.Contains(i.Id)), .. reflections];
    }

    // #6520 — folds the actor's own owned (SlotOwner.Practitioner) venue-less/hoteling slots into their
    // student-facet commitments, deduped by id (a slot the actor both owns and has booked is not a real
    // case, but dedup is free insurance). Pure — extracted for direct test.
    // #8308 — the student's own commitments, and of the tracked (followed) leg only the twins of what they booked (they keep the richer projection). Nothing else followed reaches «Актуальне»
    // or the calendar; the one place that decides it, so a test can hold it.
    internal static IReadOnlyList<IEventFeedItem> MergeOwnWithBookedTwins(IReadOnlyList<IEventFeedItem> commitments, IReadOnlyList<IEventFeedItem> tracked)
    {
        var bookedSlots = commitments.Where(c => c.BookingId.HasValue).Select(c => c.Id).ToHashSet();
        return MergeActual(commitments, KeepBookedOnly(tracked, bookedSlots));
    }

    // #8249 — of the tracked (followed) open classes, only those the student has booked survive in the feed.
    internal static IReadOnlyList<IEventFeedItem> KeepBookedOnly(IReadOnlyList<IEventFeedItem> tracked, IReadOnlySet<Guid> bookedSlots) =>
        [.. tracked.Where(t => bookedSlots.Contains(t.Id))];

    internal static IReadOnlyList<IEventFeedItem> MergeOwnedSlots(
        IReadOnlyList<IEventFeedItem> studentCommitments, IReadOnlyList<IEventFeedItem> ownedSlots) =>
        [.. studentCommitments.Concat(ownedSlots).DistinctBy(i => i.Id)];

    // Pure merge of own commitments with tracked open slots (extracted for direct test). A tracked slot
    // the student has booked keeps its richer tracked projection but gains the booked badge; own bookings
    // with no tracked twin come through as-is; deduped by slot.
    internal static IReadOnlyList<IEventFeedItem> MergeActual(
        IReadOnlyList<IEventFeedItem> commitments, IReadOnlyList<IEventFeedItem> tracked)
    {
        // #3288 — keyed by SLOT, and a slot can legitimately carry more than one commitment row, so this
        // must GROUP rather than ToDictionary. It used to throw ArgumentException on the second row —
        // before the .DistinctBy two lines down could dedupe it, and outside every SafeLoadAsync guard in
        // ActualAsync — so one duplicated booking took the entire «Актуальне» screen down and kept it
        // down. Which of the two bookings badges the row does not matter to the reader: the card says
        // «you are going», and that is true of either.
        var bookedBySlot = commitments
            .Where(c => c.BookingId.HasValue)
            .GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => g.First().BookingId!.Value);
        // #8147 — the classes the person waits for: a tracked twin of one keeps its richer projection and gains the place, as a booked one gains the booking.
        var queuedBySlot = commitments
            .Where(c => c.ViewerQueuePlace is > 0)
            .GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => g.First().ViewerQueuePlace!.Value);
        var trackedSlots = tracked.Select(t => t.Id).ToHashSet();

        var merged = tracked.Select(t =>
            bookedBySlot.TryGetValue(t.Id, out var bookingId) ? AsBooked(t, bookingId)
            : queuedBySlot.TryGetValue(t.Id, out var place) ? AsQueued(t, place)
            : t);
        var ownOnly = commitments.Where(c => !trackedSlots.Contains(c.Id));
        return merged.Concat(ownOnly).DistinctBy(i => i.Id).ToList();
    }

    // #8163 / C7 — the viewer's role on a calendar event comes from the facet it was loaded through: a teacher's schedule is taught, a host's is the space's, and in the student's «Актуальне»
    // only a booked class is attended (a followed class the student has not booked has no role). Only the commitment DTO carries it; any other shape passes through unstamped.
    internal static IEnumerable<IEventFeedItem> WithRole(IEnumerable<IEventFeedItem> items, FeedRole facet) =>
        items.Select(i => i is FeedEventItemDto d && RoleOf(d, facet) is { } role ? d with { Role = role } : i);

    private static CalendarEventRole? RoleOf(IEventFeedItem item, FeedRole facet) => facet switch
    {
        FeedRole.Teacher => CalendarEventRole.Teaching,
        FeedRole.Host => CalendarEventRole.OwnSpace,
        FeedRole.Student when item.BookingId.HasValue => CalendarEventRole.Attending,
        _ => null,
    };

    // #6962 — only the two tracked-slot DTOs carry a source; any other shape passes through as Own.
    internal static IEnumerable<IEventFeedItem> WithSource(IEnumerable<IEventFeedItem> items, CalendarEventSource source) =>
        items.Select(i => i switch
        {
            StudentFeedItemDto d => d with { CalendarSource = source },
            DiscoverySlotFeedItemDto d => d with { CalendarSource = source },
            _ => i,
        });

    // Re-projects a tracked (open-slot) item as booked — keeps its richer instructor/capacity/avatar
    // projection while flagging the student's booking so the card renders the booked badge.
    private static FeedEventItemDto AsBooked(IEventFeedItem tracked, Guid bookingId) => new(
        SlotId: tracked.Id,
        Title: tracked.Title,
        StartUtc: tracked.StartUtc,
        EndUtc: tracked.EndUtc,
        StudioName: tracked.StudioName,
        InstructorDisplayName: tracked.InstructorName ?? string.Empty,
        CapacityTotal: tracked.CapacityTotal,
        CapacityBooked: tracked.CapacityBooked,
        InstructorPhotoUrl: tracked.InstructorPhotoUrl,
        Location: tracked.Location,
        BookingId: bookingId,
        DisciplineElement: tracked.AccentElement);

    // #8147 — a tracked (open-slot) item as one the person waits for: the same projection, with their place in the line and no booking.
    private static FeedEventItemDto AsQueued(IEventFeedItem tracked, int place) => new(
        SlotId: tracked.Id,
        Title: tracked.Title,
        StartUtc: tracked.StartUtc,
        EndUtc: tracked.EndUtc,
        StudioName: tracked.StudioName,
        InstructorDisplayName: tracked.InstructorName ?? string.Empty,
        CapacityTotal: tracked.CapacityTotal,
        CapacityBooked: tracked.CapacityBooked,
        InstructorPhotoUrl: tracked.InstructorPhotoUrl,
        Location: tracked.Location,
        DisciplineElement: tracked.AccentElement,
        QueuePlace: place);

    // «Обране» (#2412) — one lens over everything the student follows: the followed teachers' AND followed
    // studios' upcoming public slots, merged and deduped by slot (a slot reachable via both a followed
    // teacher and their studio renders once). Each half is guarded so one failing follow query degrades to
    // empty rather than blanking the whole lens.
    private async Task<IReadOnlyList<IEventFeedItem>> FavoritesAsync(PlatformActorId studentId, TenantId? tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        // #2820 — the people leg now projects the followed PEOPLE as person cards (even those with no
        // upcoming class), not their slots; the studios leg keeps its slot cards. A mixed cell: the
        // people you follow, and the classes of the studios you follow.
        var people = await SafeLoadAsync("favorites:followed-people", () => FollowedPeopleAsync(studentId, from, to)).ConfigureAwait(false);
        var studios = await SafeLoadAsync("favorites:followed-studios", () => FollowedStudiosAsync(studentId, tenantId, from, to)).ConfigureAwait(false);
        return people.Concat(studios).DistinctBy(i => i.Id).ToList();
    }

    private async Task<IReadOnlyList<IEventFeedItem>> FollowedPeopleAsync(PlatformActorId studentId, DateTimeOffset from, DateTimeOffset to)
        => await _followedPeople.GetAsync(studentId, from, to, CancellationToken.None).ConfigureAwait(false);

    // #5839 / DEC-131 — tenantId is the viewer's currently-operated tenant (may be null for a pure
    // student facet); threaded into DiscoveryFeedSource so a viewer following/tracking their own studio
    // never sees their own class tagged «· гість» (same suppression WorkspaceUpcomingSource got in #5769; that source was removed in #6368).
    private async Task<IReadOnlyList<IEventFeedItem>> FollowedStudiosAsync(PlatformActorId studentId, TenantId? tenantId, DateTimeOffset from, DateTimeOffset to)
        => await _followedStudios.GetAsync(studentId, from, to, CancellationToken.None, viewerTenantId: tenantId).ConfigureAwait(false);

    private async Task<IReadOnlyList<IEventFeedItem>> FollowedActorsIntentAsync(PlatformActorId followerId, TenantId? tenantId, DateTimeOffset from, DateTimeOffset to)
        => await _followedActors.GetAsync(followerId, from, to, CancellationToken.None, viewerTenantId: tenantId).ConfigureAwait(false);

    private static FeedGroup Bind(
        FeedGroupDescriptor d,
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> loader)
        => new(d.Id, d.LabelKey, d.AllowsCreate, d.Role, loader, d.ViewId);

    // The bound sub-views of one parent share its Id and sit adjacent in `groups`; they become ONE ring cell
    // whose own content is its first bound view, labelled with the parent's name. A view whose guard failed
    // is simply absent — and a cell left with a single view carries no axis at all (FeedGroup.HasSubViews).
    internal static List<FeedGroup> FoldSubViews(List<FeedGroup> groups, IReadOnlyList<FeedGroupDescriptor> resolved)
    {
        var parentLabel = resolved.Where(r => r.SubViews is { Count: > 0 }).ToDictionary(r => r.Id, r => r.LabelKey);
        if (parentLabel.Count == 0)
            return groups;

        var folded = new List<FeedGroup>(groups.Count);
        foreach (var byId in groups.GroupBy(g => g.Id))
        {
            if (!parentLabel.TryGetValue(byId.Key, out var label))
            {
                folded.AddRange(byId);
                continue;
            }

            var views = byId.ToList();
            folded.Add(views[0] with { LabelKey = label, ViewId = null, SubViews = views });
        }

        return folded;
    }
}
