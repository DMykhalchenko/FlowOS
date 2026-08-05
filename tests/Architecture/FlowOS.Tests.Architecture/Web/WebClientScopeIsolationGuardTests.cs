using System.Reflection;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #2454: every EF DbContext is registered Scoped, and in Blazor Server a
/// DI scope is the CIRCUIT — sharing one DbContext across a page and its children lets two
/// overlapping component operations race on it and crash (#2453). Per ADR-0014, a migrated
/// Web-layer I*Client implementation isolates each operation in its own DI child scope
/// (IServiceScopeFactory, see StudioSettingsClient) instead of constructor-injecting a
/// circuit-lifetime Scoped repository/handler/DbContext. This allowlist tracked clients not yet
/// migrated; it is now EMPTY — every Web client is migrated, and both allowlists in this file were
/// emptied by #3586, which finished the feed-source half. Do not add new names to either.
///
/// The rollout lost its tracking issue twice — #2454 opened it and closed with 17 clients still
/// listed; #3406 restored the tracking and closed with three feed sources still listed (#3586). Both
/// times a reader following the pointer landed on a finished issue and read the remainder as done.
/// That is why there is no issue pointer here any more: the guards below ARE the tracker, and an
/// empty allowlist is a fact the test enforces rather than a claim a comment makes.
/// </summary>
public sealed class WebClientScopeIsolationGuardTests
{
    private static readonly HashSet<string> NotYetMigrated = new(StringComparer.Ordinal)
    {
        // CrmAdminClient migrated (#2168): it raced the circuit's CrmDbContext and the «Клієнти» cell's own
        // SafeLoadAsync swallowed the crash — so a studio with seven clients was told "Nobody joined in this
        // period." A degraded cell is worse than a broken one: it is calm, wrong, and believable.
        // ScheduleAdminClient migrated (#3396): it injected ten handlers plus IBookingRepository, so every
        // /me/feed load queried the circuit's DbContext through it while the page's own ring/entitlement
        // reads were in flight — 31 «A second operation was started on this context instance» in five
        // minutes on staging, and twice the concurrent use desynchronised the Npgsql wire protocol
        // («Internal Npgsql bug: unexpected value 215 of enum BackendMessageCode»). That last part is why
        // it mattered more than the noise suggested: a desynced connection can also return the WRONG ROWS
        // without throwing at all, and SafeLoadAsync was swallowing the throwing half into an empty cell.
        // StudentBookingClient migrated (#3138): it raced the circuit's DbContext and emptied the «Актуальне»
        // commitment feed intermittently — a booked-history half that silently vanished, found live while
        // verifying #3110's attendance mark that rides on those same rows.
        // EventDetailClient migrated (#3139): it constructor-injected NINE circuit-lifetime dependencies
        // and runs on the event-detail pane's circuit while the master feed/calendar queries the same
        // DbContext — every method now opens its own IServiceScopeFactory child scope.
        // BookingAdminClient migrated (#3146): it constructor-injected TWELVE circuit-lifetime dependencies
        // (handlers + IBookingRepository + the Check/Lookup composites) and backs the roster/consumption
        // reads (GetSlotBookingsAsync, used by SealedVisitConsumptionAdapter/AttendanceAdminClient) that run
        // on the circuit alongside other components — every method now opens its own IServiceScopeFactory scope.
        // PublicScheduleClient migrated (#3152): it constructor-injected ITenantRepository + two calendar
        // handlers + IBookingRepository + IScheduleSlotRepository and backs the public /s/{slug} schedule/
        // calendar/slot-detail surfaces — every method now opens its own IServiceScopeFactory child scope.
        // StudentMembershipClient migrated (#3149): it constructor-injected GetClientMembershipsAcrossTenants-
        // QueryHandler + ITenantRepository and ran them on the /me/profile circuit's DbContext — the method
        // now opens its own IServiceScopeFactory child scope.
        // PaymentAdminClient migrated (#3467): it constructor-injected two Payments handlers and backs
        // CheckoutPage — every method now opens its own IServiceScopeFactory child scope.
        // StudentPaymentMethodsClient migrated (#2583): it raced the circuit's CrmDbContext and crashed
        // /me/settings into the ErrorBoundary the moment the shell's init gained one more await.
        // StudentClient migrated (#3455): StudentMeLayout @injects it, so its six handlers plus
        // ITenantRepository ran on the circuit's DbContext concurrently with the own load of EVERY
        // /me/* page underneath that layout — the widest reach in the #3406 Tier 2 set. Every method
        // now opens its own IServiceScopeFactory child scope; SetDisciplinePreferencesAsync keeps its
        // two handlers in ONE scope, because the activation writes the profile the next step reads.
        // TrustReflectionClient migrated (#3461): it constructor-injected eight Attendance/Practitioner
        // handlers plus IActOccurrenceRepository and IClientRepository, and it backs the closing form —
        // reached from the same circuit as the feed row that leads into it, inside a 24h window nobody
        // gets twice. Every method now opens its own IServiceScopeFactory child scope; the private
        // helpers (TenantOfAsync, HasConfirmedBookingAsync, AppendToTrustLedgerAsync) take the scope's
        // resolved dependencies as parameters, so a helper cannot silently open a SECOND scope and read
        // through a different DbContext than the caller that decided to call it.
        // ProfileHeroClient migrated (#3157): it constructor-injected nine Attendance/Scheduling/Platform
        // query handlers + ITenantRepository (and the profile hero backs /me/profile) — both methods now
        // open their own IServiceScopeFactory child scope, and the shared BuildEvents/ExpandDistribution
        // helpers take the scope-resolved deps as parameters.
        // PractitionerClient migrated (#3456): it constructor-injected FIFTEEN handlers plus
        // MediaUploadService — the largest surface in the allowlist. Reached from
        // PractitionerGateLayout via PractitionerGateState on every practitioner page, plus 12
        // further consumers including the public PractitionerPublicProfilePage and
        // PlatformContentPublicPage. Every method now opens its own IServiceScopeFactory child scope.
        // TrustLedgerClient migrated (#2489): it raced the circuit's DbContext and crashed the ONLY place a
        // practitioner can see their own trust — found by looking at the surface, not by a test.
        // HostPaymentClient migrated (#3453): it constructor-injected five Payments handlers plus
        // IPaymentRepository and was the highest-blast-radius entry in the #3406 triage — reached both
        // from PaymentsFeedSource on the /me/feed ring (guard-blind until #3440's detector fix) and
        // directly from FeedPage/PaymentDetail/RecordPaymentSheet on the same circuit. Every method now
        // opens its own IServiceScopeFactory child scope.
        // DiscoverClient migrated (#3463): it constructor-injected two Practitioner/Platform handlers
        // (IDisciplineTaxonomyReader stays constructor-injected — AddSingleton, no DbContext) and backs
        // FindSpacePage, which also injects IPractitionerClient (#3456) — every method now opens its own
        // IServiceScopeFactory child scope.
        // PersonalNotificationsClient migrated (#2673): the header bell polls the unread count every 30s for
        // the life of the circuit, while NotificationsPage reads through the same client on that same
        // circuit — a timer aimed at the page, sharing one DbContext with it.
        // PractitionerScheduleClient migrated (#3454): it constructor-injected five Practitioner/Scheduling
        // handlers and was reached from SpacesFeedSource (guard-blind until #3440), FeedPage's direct
        // @inject, and SpaceDetail — same /me/feed ring shape as #3396.
        // CollaborationClient migrated (#3457): it constructor-injected ten Practitioner/Notifications
        // handlers plus ITenantRepository — the largest Tier 1 surface in the #3406 triage. It was
        // SpacesFeedSource's last unmigrated dependency, so SpacesFeedSource comes off
        // FeedSourcesNotYetMigrated in this same change.
        // AttendanceAdminClient migrated (#3458): it constructor-injected ten Attendance/Scheduling
        // handlers and backs the ClassConductSheet roster on the EventDetail pane — a pane that already
        // @injects the migrated IEventDetailClient (#3139), so half of it was isolated and half of it
        // still ran on the circuit's DbContext beside it. Every method now opens its own
        // IServiceScopeFactory child scope; the multi-read operations (open / seal / roster) keep their
        // sequential steps in ONE scope, since the hazard is sharing the CIRCUIT's context, not a scope.
        // PublicContentClient migrated (#3468): it constructor-injected ITenantRepository plus one
        // ContentHub handler and backs PublicContentPage — the method now opens its own
        // IServiceScopeFactory child scope.
        // PlatformContentAdminClient migrated (#3464): it constructor-injected eight ContentHub
        // handlers and backs three content-hub admin pages — every method now opens its own
        // IServiceScopeFactory child scope.
        // PublicPlatformContentClient migrated (#3469): it constructor-injected one ContentHub
        // handler and backs PlatformContentPublicPage, which also injects IPractitionerClient
        // (#3456) — the method now opens its own IServiceScopeFactory child scope.
        // TelegramAdminClient migrated (#3466): it constructor-injected three Telegram handlers and
        // backs TelegramSettingsBody — every method now opens its own IServiceScopeFactory child scope.
        // PrivacyRequestClient migrated (#3465): it constructor-injected three Platform privacy
        // handlers and backs PrivacySettingsBody — every method now opens its own
        // IServiceScopeFactory child scope.
        // FollowClient migrated (#3154): it constructor-injected five Relationships command/query handlers +
        // IEdgeRepository and backs the «Мої вчителі»/«Мої студії» follow toggles — every method now opens
        // its own IServiceScopeFactory child scope.
        // PaymentProviderConnectionsClient migrated (#3459): it constructor-injected nine Payments
        // handlers and backs PaymentsSettingsBody, CreateSlotPage, and the public BookingPage — every
        // method now opens its own IServiceScopeFactory child scope.
        // StudioInstructorClient migrated (#3460): it constructor-injected two Scheduling handlers plus
        // MediaUploadService and backs InstructorsPage, CreateStudioInstructorPage, and CreateSlotPage —
        // which also holds IPaymentProviderConnectionsClient, so that one form no longer carries any
        // unmigrated client. Every method now opens its own IServiceScopeFactory child scope.
        // HostCalendarClient migrated (#3462): it constructor-injected five Scheduling handlers plus
        // MediaUploadService and backs VenuesPage/CreateHallPage. ScheduleAdminClient and
        // StudioInstructorClient already resolved it per-operation, so those paths were already safe —
        // this was the last direct constructor-injection of it. Every method now opens its own
        // IServiceScopeFactory child scope.
    };

    // "Query" joined this list in #3586, and how it got there is the point. AchievementsFeedSource
    // constructor-injected IProEntitlementQuery — AddScoped over ISubscriptionRepository, so the circuit's
    // PlatformDbContext — and sat on the /me/feed ring reported CLEAN, because the detector matched names
    // and that name ends in Query. The ring build beside it already read the SAME dependency from a child
    // scope (#3200), so the codebase knew the dependency was hazardous while the guard blessed it.
    //
    // That is the THIRD suffix to slip past (Client → #3440, Query → here), which says the shape of this
    // check is wrong rather than its contents: a name is not a lifetime. #3587 replaces it with the real
    // question — is this parameter registered Scoped in the app's own ServiceCollection? — which needs no
    // list at all. Until then, adding a suffix here is a patch on a detector that will be blind again.
    private static readonly string[] CircuitLifetimeSuffixes = ["Repository", "Handler", "Query"];

    [Fact]
    public void MigratedWebClients_DoNotConstructorInjectCircuitLifetimeDependencies()
    {
        var offenders = new List<string>();

        foreach (var type in WebClientTypes())
        {
            if (NotYetMigrated.Contains(type.Name))
                continue;

            var ctor = type
                .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .OrderByDescending(c => c.GetParameters().Length)
                .FirstOrDefault();
            if (ctor is null)
                continue;

            var bad = ctor.GetParameters()
                .Select(p => p.ParameterType)
                .Where(IsCircuitLifetimeDependency)
                .Select(p => p.Name)
                .ToArray();

            if (bad.Length > 0)
                offenders.Add($"{type.Name}({string.Join(", ", bad)})");
        }

        Assert.True(
            offenders.Count == 0,
            "These migrated Web clients still constructor-inject a circuit-lifetime Scoped dependency " +
            "(repository/handler/DbContext) instead of resolving it per-operation via IServiceScopeFactory " +
            $"(ADR-0014): {string.Join("; ", offenders)}");
    }

    // DORMANT while the allowlist is empty (#3586) — with no names on it this can never fail, so do not
    // read it as live protection. It guards the one thing the check above cannot: a name left on the list
    // after its class was renamed or deleted, which would silently exempt nothing while looking like it
    // exempts something. It wakes up only if a name is ever added back, which the rule above forbids.
    [Fact]
    public void NotYetMigratedAllowlist_HasNoStaleEntries()
    {
        var knownClientNames = WebClientTypes().Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var stale = NotYetMigrated.Where(name => !knownClientNames.Contains(name)).ToArray();

        Assert.True(
            stale.Length == 0,
            $"Allowlist names no longer match any I*Client implementation (renamed, removed, or migrated — " +
            $"drop them from NotYetMigrated): {string.Join(", ", stale)}");
    }

    // #3406 — the hazard also travels wrapped. An UNMIGRATED client is a Scoped object holding
    // circuit-lifetime handlers, so injecting it is injecting them; but its type name ends in
    // "Client", which the suffix list above does not recognise. That blind spot was not theoretical:
    // PaymentsFeedSource (IHostPaymentClient) and SpacesFeedSource (ICollaborationClient,
    // IPractitionerScheduleClient) PASSED this guard while carrying the whole race onto the /me/feed
    // ring — the same surface and the same shape as #3396. A guard that reads the suffix rather than
    // the lifetime blesses whatever renames itself.
    // DORMANT while NotYetMigrated is empty (#3586) — with no names on the list this can never return true,
    // so the third clause of IsCircuitLifetimeDependency below is a no-op today. Do not read it as live
    // protection for the wrapped case; the live protection is that no unmigrated client exists to wrap.
    private static bool IsUnmigratedClientInterface(Type type) =>
        type.Name.StartsWith('I') && NotYetMigrated.Contains(type.Name[1..]);

    private static bool IsCircuitLifetimeDependency(Type type) =>
        CircuitLifetimeSuffixes.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal))
        || type.Name.Contains("DbContext", StringComparison.Ordinal)
        || IsUnmigratedClientInterface(type);

    private static IEnumerable<Type> WebClientTypes() =>
        typeof(FlowOS.Web.Admin.IStudioSettingsClient).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Client", StringComparison.Ordinal))
            .Where(t => t.GetInterfaces().Any(i => i.Name.EndsWith("Client", StringComparison.Ordinal)));

    // #2721 — a feed source is the same hazard wearing a different suffix, and this guard did not look at
    // one of them. They constructor-inject Application handlers, they live on the circuit, and they load
    // while the components around them are loading: TrustReflectionFeedSource lost that race against the
    // circuit's AttendanceDbContext, SafeLoadAsync swallowed the crash, and the feed rendered calmly
    // WITHOUT the pending-reflection row — the only door to /me/reflection/{id}, inside a 24h window.
    // The ones below are not yet migrated. The list is here so the remaining hazard is a ledger anyone can
    // read, not a silence: remove a name when its source resolves per-operation, never add one.
    private static readonly HashSet<string> FeedSourcesNotYetMigrated = new(StringComparer.Ordinal)
    {
        // PractitionerDiscoveryFeedSource migrated (#3069): it held FIVE circuit-lifetime dependencies and
        // lost the race on the demo seed every time — 12-38 "A second operation was started on this
        // context instance" per load, and Discover rendered an empty cell rather than an error, exactly
        // as the note above predicts. Found while trying to SCREENSHOT a change to that cell (#2818):
        // the surface would not load, and the log said why. No suite reaches this — a component test
        // runs no circuit and no database.
        // HostCommitmentFeedSource / TeacherCommitmentFeedSource / FollowedStudiosFeedSource /
        // FollowedActorsIntentFeedSource migrated (#3200): they are the three facet arms of «Актуальне» and
        // its tracked legs, and they lost the race against the ring build — which since #3181 reads the
        // studio's Pro entitlement off the circuit PlatformDbContext — so the active feed's own commitments
        // and followed sources vanished into SafeLoadAsync's empty degrade. Found live via Serilog while
        // verifying #3191; a component test runs no circuit and no database, so no suite reached it. Each now
        // opens its own IServiceScopeFactory child scope per load (the followed legs resolve DiscoveryFeedSource
        // from that scope too, isolating it for this path).
        // TeacherFeedSource migrated (#3574): it held GetTeacherFeedHandler + ITenantRepository +
        // IHallRepository and backs the teacher's «Розклад» group on the /me/feed ring, so its read raced
        // the page's own queries on the circuit's DbContext — reproduced live on a dev server against clean
        // main: «A second operation was started on this context instance» out of
        // StudioInstructorRepository.GetByLinkedActorIdsAsync, degraded by SafeLoadAsync into an empty
        // cell. Each load now opens its own IServiceScopeFactory child scope; the race itself is covered
        // behaviourally by TeacherFeedSourceScopeIsolationTests (the shape guard here cannot see a race).
        // DiscoveryFeedSource migrated (#3586): it held GetPublicOpenSlotsHandler + ITenantRepository +
        // IHallRepository + GetOwnPractitionerProfileHandler and backs the Discover cell straight off the
        // circuit. Its followed-teacher / followed-studio / tracked-actor legs were already safe — they
        // resolve it from their own child scope (#3200) — so only the direct Discover path carried the
        // race. IPersonAvatarClient stays constructor-injected: it opens its own scope per operation.
        // HostFeedSource migrated (#3586): it held GetHostFeedHandler + ITenantRepository +
        // IHallRepository and backs the «Студія» ring cell — the exact twin of TeacherFeedSource (#3574).
        // NewStudentsFeedSource migrated (#3586): it held GetNewStudentsForTeacherHandler +
        // GetOwnPractitionerProfileHandler and backs the «Нові учні» ring cell. IPersonAvatarClient and
        // IDisciplineTaxonomyReader stay constructor-injected — the first opens its own scope per
        // operation, the second is AddSingleton over an in-memory taxonomy, so neither is circuit-lifetime.
        //
        // These last three differ from the earlier entries in ONE way worth recording, so nobody copies
        // the wrong narrative onto them: the two ring cells are NOT wrapped in SafeLoadAsync
        // (DefaultActiveFeedStore line ~118 — a dedicated lens that fails should surface its own error),
        // so a lost race there was loud, not the calm empty cell of #3396. Fixed on shape, not on a
        // captured live exception.
        // #3406 — these were never migrated; they were INVISIBLE. Both inject an unmigrated client
        // rather than a bare handler, and until #3440 the check read the type-name suffix, so
        // "Client" slipped past a list of Repository/Handler/DbContext and the guard reported them clean.
        // Both are on the ring that DefaultActiveFeedStore fans out — the /me/feed surface where the same
        // race produced 31 «A second operation was started on this context instance» in five minutes
        // (#3396). They come off this list when their client comes off NotYetMigrated, not before: the
        // entry exists only because the client does.
        // PaymentsFeedSource migrated (#3453): its only dependency, IHostPaymentClient, is migrated —
        // the source now resolves through an already scope-isolated client, so it carries no hazard.
        // SpacesFeedSource migrated (#3457): both its dependencies (ICollaborationClient,
        // IPractitionerScheduleClient) are now migrated, so it resolves through already
        // scope-isolated clients and carries no hazard.
    };

    [Fact]
    public void MigratedFeedSources_DoNotConstructorInjectCircuitLifetimeDependencies()
    {
        var offenders = new List<string>();

        foreach (var type in FeedSourceTypes())
        {
            if (FeedSourcesNotYetMigrated.Contains(type.Name))
                continue;

            var ctor = type
                .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .OrderByDescending(c => c.GetParameters().Length)
                .FirstOrDefault();
            if (ctor is null)
                continue;

            var bad = ctor.GetParameters()
                .Select(p => p.ParameterType)
                .Where(IsCircuitLifetimeDependency)
                .Select(p => p.Name)
                .ToArray();

            if (bad.Length > 0)
                offenders.Add($"{type.Name}({string.Join(", ", bad)})");
        }

        Assert.True(
            offenders.Count == 0,
            "These feed sources constructor-inject a circuit-lifetime Scoped dependency instead of resolving " +
            "it per-operation via IServiceScopeFactory (#2721, ADR-0014). A feed source that loses this race " +
            "does not crash the page — SafeLoadAsync degrades it to empty and the cell lies quietly: " +
            $"{string.Join("; ", offenders)}");
    }

    // DORMANT while the allowlist is empty (#3586) — same reading as NotYetMigratedAllowlist_HasNoStaleEntries.
    [Fact]
    public void FeedSourceAllowlist_HasNoStaleEntries()
    {
        var known = FeedSourceTypes().Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var stale = FeedSourcesNotYetMigrated.Where(name => !known.Contains(name)).ToArray();

        Assert.True(
            stale.Length == 0,
            $"Allowlist names no longer match any feed source (renamed or removed — drop them): {string.Join(", ", stale)}");
    }

    private static IEnumerable<Type> FeedSourceTypes() =>
        typeof(FlowOS.Web.Admin.IStudioSettingsClient).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("FeedSource", StringComparison.Ordinal));
}
