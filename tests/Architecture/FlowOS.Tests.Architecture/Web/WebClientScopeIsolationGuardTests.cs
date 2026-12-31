using FlowOS.Web;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #2454: every EF DbContext is registered Scoped, and in Blazor Server a
/// DI scope is the CIRCUIT — sharing one DbContext across a page and its children lets two
/// overlapping component operations race on it and crash (#2453). Per ADR-0014, a migrated
/// Web-layer composition type (I*Client implementation, feed source, …) isolates each operation
/// in its own DI child scope (IServiceScopeFactory, see StudioSettingsClient) instead of
/// constructor-injecting a circuit-lifetime Scoped repository/handler/DbContext.
///
/// #3587 — the detector used to ask "does this constructor parameter's TYPE NAME end in
/// Repository/Handler/Query/DbContext, or in Client?". A name is not a lifetime, and the list was
/// extended three times, each time after the hazard had already shipped ("Client" → #3440,
/// "Query" → #3586). It now asks the real question: is this parameter registered SCOPED in the
/// app's own ServiceCollection (captured from the real Program.cs via WebApplicationFactory,
/// same technique as ProductionServiceGraphTests), and does it live OUTSIDE FlowOS.Web — i.e. is
/// it an Application/Infrastructure dependency reaching straight into the circuit, rather than
/// composition between two already-covered Web types? No suffix list, no per-hazard patch.
///
/// The POPULATION checked no longer depends on a *Client / *FeedSource name either — it is
/// derived from the registrations themselves: every Scoped Web type registered behind an
/// interface (the shape every I*Client implementation has), plus every concrete type
/// DefaultActiveFeedStore's own constructor names (the shape every feed lens has — see
/// FeedLensTypes below for why that reflects the ring rather than guesses at it).
///
/// The rollout lost its tracking issue twice — #2454 opened it and closed with 17 clients still
/// listed; #3406 restored the tracking and closed with three feed sources still listed (#3586).
/// Both allowlists below are EMPTY — every covered type is migrated — and stay that way; do not
/// add a name back without also migrating the class it names.
/// </summary>
public sealed class WebClientScopeIsolationGuardTests : IDisposable
{
    private static readonly Assembly WebAssembly = typeof(FlowOS.Web.Admin.IStudioSettingsClient).Assembly;

    private readonly ScopeGraphWebFactory _factory = new();
    private readonly Lazy<IReadOnlyDictionary<Type, ServiceLifetime>> _lifetimeByServiceType;

    public WebClientScopeIsolationGuardTests()
    {
        _lifetimeByServiceType = new Lazy<IReadOnlyDictionary<Type, ServiceLifetime>>(() =>
            // GroupBy + Last(): a service type registered more than once (IOutboxEventHandler,
            // ISeedScenario, …) resolves to its LAST registration for a single-value injection —
            // the same rule the DI container itself uses.
            _factory.CapturedServices
                .GroupBy(d => d.ServiceType)
                .ToDictionary(g => g.Key, g => g.Last().Lifetime));
    }

    public void Dispose() => _factory.Dispose();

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
        //
        // #2721 — a feed source is the same hazard wearing a different suffix, and the guard did not look
        // at one of them until #3406/#3440. They constructor-inject Application handlers, live on the
        // circuit, and load while the components around them are loading:
        // PractitionerDiscoveryFeedSource migrated (#3069): it held FIVE circuit-lifetime dependencies and
        // lost the race on the demo seed every time — 12-38 "A second operation was started on this
        // context instance" per load, and Discover rendered an empty cell rather than an error. Found
        // while trying to SCREENSHOT a change to that cell (#2818): the surface would not load, and the
        // log said why. No suite reaches this — a component test runs no circuit and no database.
        // HostCommitmentFeedSource / TeacherCommitmentFeedSource / FollowedStudiosFeedSource /
        // FollowedActorsIntentFeedSource migrated (#3200): they are the three facet arms of «Актуальне» and
        // its tracked legs, and they lost the race against the ring build — which since #3181 reads the
        // studio's Pro entitlement off the circuit PlatformDbContext — so the active feed's own commitments
        // and followed sources vanished into SafeLoadAsync's empty degrade. Found live via Serilog while
        // verifying #3191. Each now opens its own IServiceScopeFactory child scope per load.
        // TeacherFeedSource migrated (#3574): it held GetTeacherFeedHandler + ITenantRepository +
        // IHallRepository and backs the teacher's «Розклад» group on the /me/feed ring, reproduced live on
        // a dev server against clean main. Each load now opens its own IServiceScopeFactory child scope;
        // the race itself is covered behaviourally by TeacherFeedSourceScopeIsolationTests (the shape
        // guard here cannot see a race).
        // DiscoveryFeedSource / HostFeedSource / NewStudentsFeedSource migrated (#3586): the direct-Discover,
        // «Студія», and «Учні» ring cells — the exact twins of TeacherFeedSource (#3574) and the
        // AchievementsFeedSource IProEntitlementQuery hole that gave #3587 its name.
        // PaymentsFeedSource migrated (#3453): its dependency IHostPaymentClient is migrated — the
        // source resolves through an already scope-isolated client, so it carries no hazard. #4642 added
        // a second dependency, IRentChargeClient (RentChargeClient), built scope-isolated from the start
        // (ADR-0014) — still no hazard, just no longer "only" one dependency.
        // SpacesFeedSource migrated (#3457): both its dependencies (ICollaborationClient,
        // IPractitionerScheduleClient) are now migrated, so it resolves through already scope-isolated
        // clients and carries no hazard.
        //
        // #3587 — GamificationTriggerService is deliberately NOT in this allowlist. It no longer injects
        // IProEntitlementQuery (the Pro gate was lifted, #6960/DEC-173) and is resolved only as a
        // minimal-API endpoint delegate parameter, so it never shares a DbContext with a Blazor component.
    };

    [Fact]
    public void CircuitScopedWebCompositionTypes_DoNotConstructorInjectApplicationOrInfrastructureScopedDependencies()
    {
        var offenders = new List<string>();

        foreach (var type in CircuitScopedWebCompositionTypes())
        {
            if (NotYetMigrated.Contains(type.Name))
                continue;

            var ctor = LargestConstructorOf(type);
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
            "These circuit-scoped Web composition types still constructor-inject a Scoped Application/" +
            "Infrastructure dependency (repository/handler/DbContext) instead of resolving it per-operation " +
            $"via IServiceScopeFactory (ADR-0014): {string.Join("; ", offenders)}");
    }

    // DORMANT while the allowlist is empty — with no names on it this can never fail, so do not read it as
    // live protection. It guards the one thing the check above cannot: a name left on the list after its
    // class was renamed or deleted, which would silently exempt nothing while looking like it exempts
    // something. It wakes up only if a name is ever added back, which the rule above forbids.
    [Fact]
    public void NotYetMigratedAllowlist_HasNoStaleEntries()
    {
        var known = CircuitScopedWebCompositionTypes().Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var stale = NotYetMigrated.Where(name => !known.Contains(name)).ToArray();

        Assert.True(
            stale.Length == 0,
            $"Allowlist names no longer match any circuit-scoped Web composition type (renamed, removed, or " +
            $"migrated — drop them from NotYetMigrated): {string.Join(", ", stale)}");
    }

    // #3587 controls — the suffix guard was verified the same way in #3586, and a detector that has
    // never answered "no" is not evidence (AGENTS.md → Evidence). These prove IsCircuitLifetimeDependency
    // actually discriminates on the real ServiceCollection rather than always agreeing.
    [Fact]
    public void Control_ARegisteredScopedApplicationHandler_IsFlagged()
    {
        // FlowOS.Modules.Platform.Application types are Scoped-registered by AddPlatformInfrastructure and
        // live outside FlowOS.Web — exactly the shape #3586's IProEntitlementQuery slipped past as.
        var handlerType = typeof(FlowOS.Modules.Platform.Application.Subscriptions.GrandfatherProTrialHandler);

        Assert.True(_lifetimeByServiceType.Value.TryGetValue(handlerType, out var lifetime), "control handler must be registered");
        Assert.Equal(ServiceLifetime.Scoped, lifetime);
        Assert.True(IsCircuitLifetimeDependency(handlerType));
    }

    [Fact]
    public void Control_ASingletonDependency_IsNotFlagged()
    {
        var singletonType = typeof(FlowOS.Web.Scheduling.StudioTime);

        Assert.True(_lifetimeByServiceType.Value.TryGetValue(singletonType, out var lifetime), "control singleton must be registered");
        Assert.Equal(ServiceLifetime.Singleton, lifetime);
        Assert.False(IsCircuitLifetimeDependency(singletonType));
    }

    private bool IsCircuitLifetimeDependency(Type type) =>
        _lifetimeByServiceType.Value.TryGetValue(type, out var lifetime)
        && lifetime == ServiceLifetime.Scoped
        // Composition BETWEEN two Web types (a feed source held by DefaultActiveFeedStore, a migrated
        // client held by another migrated client) is not the hazard — the composed type is itself part
        // of CircuitScopedWebCompositionTypes() and gets its OWN constructor checked below. What this
        // guards is a Web composition type reaching straight past that layer into an Application/
        // Infrastructure Scoped dependency (repository, handler, query, DbContext — whatever it is
        // named), which is exactly the shape a name-suffix list kept missing.
        && type.Assembly != WebAssembly
        // A Web client interface moved to the contracts or component library (#11831) is still a Web type, not an Application one.
        && type.Assembly != typeof(FlowOS.Web.Scheduling.IPublicScheduleClient).Assembly
        && type.Assembly != FlowOS.Web.UI.UiAssembly.Assembly
        // The circuit's own browser handle (#7505's DraftStore holds it): scoped by Blazor itself, owns no database context, and is the one framework
        // type a Web composition type has to take. Named exactly rather than excusing every non-FlowOS assembly — UserManager<T> and its Identity
        // DbContext live in framework assemblies too, and that is the hazard this guard exists for.
        && type != typeof(Microsoft.JSInterop.IJSRuntime);

    /// <summary>
    /// Every Scoped Web-assembly type reachable as a circuit composition root, discovered from the real
    /// registrations rather than guessed from a name:
    ///  - interface-backed AND actually @injected into a component: registered `AddScoped&lt;IFoo, Foo&gt;()`
    ///    where a .razor file names IFoo on an `@inject` line — the shape every I*Client implementation has
    ///    (and also IActiveFeedStore/DefaultActiveFeedStore, IActiveFacetClient, …). The `@inject` filter is
    ///    what tells a genuine circuit-facing composition type (ICrmAdminClient) apart from an
    ///    interface-backed Scoped adapter that is never resolved by a component at all — TelegramScheduleAdapter,
    ///    the outbox IOutboxEventHandler consumers, GamificationTriggerService's own Achievement/Points ports —
    ///    which resolve only inside a minimal-API endpoint's per-REQUEST scope or a hosted worker's per-TICK
    ///    scope, neither of which is the Blazor circuit ADR-0014 is about. Without it, EVERY Scoped interface
    ///    in FlowOS.Web (there are dozens — see the #3587 PR description) would need its own migration or
    ///    allowlist entry for a hazard it cannot have.
    ///  - feed lenses: see <see cref="FeedLensTypes"/> — the concrete, self-registered
    ///    (`AddScoped&lt;Foo&gt;()`) types DefaultActiveFeedStore's own constructor names, which is the ring
    ///    itself telling us its members rather than a suffix guessing at them.
    /// </summary>
    private IEnumerable<Type> CircuitScopedWebCompositionTypes() =>
        InterfaceBackedWebTypes().Concat(FeedLensTypes()).Distinct();

    private IEnumerable<Type> InterfaceBackedWebTypes()
    {
        var injectedTypeNames = RazorInjectedTypeNames();

        return _factory.CapturedServices
            .Where(d => d.Lifetime == ServiceLifetime.Scoped)
            .Where(d => d.ImplementationType is not null && d.ImplementationType.Assembly == WebAssembly)
            .Where(d => d.ServiceType != d.ImplementationType)
            .Where(d => injectedTypeNames.Contains(d.ServiceType.Name))
            .Select(d => d.ImplementationType!)
            .Distinct();
    }

    /// <summary>
    /// The short type names named on an `@inject` line across every .razor file — i.e. every type a live
    /// component can actually resolve from the circuit's own scope. Read from source rather than compiled
    /// into a fixture list, so a new page's `@inject` is covered the moment it is written.
    /// </summary>
    private static HashSet<string> RazorInjectedTypeNames()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories))
        {
            foreach (Match match in InjectDirective.Matches(File.ReadAllText(file)))
            {
                var type = match.Groups["type"].Value;
                var genericStart = type.IndexOf('<');
                if (genericStart >= 0)
                    type = type[..genericStart];

                var dotIndex = type.LastIndexOf('.');
                names.Add(dotIndex >= 0 ? type[(dotIndex + 1)..] : type);
            }
        }

        return names;
    }

    private static readonly Regex InjectDirective = new(
        @"^@inject\s+(?<type>[\w\.<>,\s]+?)\s+\w+\s*$", RegexOptions.Multiline | RegexOptions.Compiled);

    private static string FindRepoRoot()
    {
        // Honour REPO_ROOT first: under the CI container's --artifacts-path the test binaries live
        // outside the source tree, so walking up from BaseDirectory can't find FlowOS.sln (#918).
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    /// <summary>
    /// #2721 — a feed source is the same hazard wearing a different suffix, and the guard used to find
    /// them by matching "FeedSource" on the type name. DefaultActiveFeedStore's own constructor already
    /// names every lens it composes (see the class itself) — reading that constructor is the mechanical
    /// equivalent with no suffix and no separate list to keep in sync: add a lens to the ring by adding
    /// it to that constructor, and it is covered here the same day.
    /// </summary>
    private IEnumerable<Type> FeedLensTypes()
    {
        var ctor = LargestConstructorOf(typeof(FlowOS.Web.Feed.DefaultActiveFeedStore));
        if (ctor is null)
            return [];

        return ctor.GetParameters()
            .Select(p => p.ParameterType)
            .Where(t => t.IsClass && t.Assembly == WebAssembly)
            .Where(t => _lifetimeByServiceType.Value.TryGetValue(t, out var lifetime) && lifetime == ServiceLifetime.Scoped)
            .Distinct();
    }

    private static ConstructorInfo? LargestConstructorOf(Type type) =>
        type
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .OrderByDescending(c => c.GetParameters().Length)
            .FirstOrDefault();
}

/// <summary>
/// Captures the ServiceCollection Program.cs actually fills — same technique as
/// ProductionServiceGraphTests (#3450) — so the guard above reads real registered lifetimes instead of
/// reconstructing a parallel container by hand (which would drift from Program.cs the first time either
/// one changed without the other).
/// </summary>
internal sealed class ScopeGraphWebFactory : WebApplicationFactory<Program>
{
    // Only the guard that compares a quiet host with a working one asks for the workers.
    public bool RunsBackgroundWork { get; init; }

    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    private IServiceCollection? _captured;

    public IServiceCollection CapturedServices
    {
        get
        {
            _ = Services; // forces the host to build, which runs the capture below
            return _captured ?? throw new InvalidOperationException("service collection was not captured");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        // The guards over this graph read every registration, the workers included (a test host drops them by default, #13880).
        builder.UseSetting("Testing:BackgroundWork", "true");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));
        builder.ConfigureTestServices(services =>
        {
            _captured = new ServiceCollection();
            foreach (var descriptor in services)
                _captured.Add(descriptor);

            // The graph is read above; the host itself runs none of it.
            if (!RunsBackgroundWork)
                services.RemoveBackgroundWork();
        });
    }
}
