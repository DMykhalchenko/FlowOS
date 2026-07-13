using System.Reflection;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #2454: every EF DbContext is registered Scoped, and in Blazor Server a
/// DI scope is the CIRCUIT — sharing one DbContext across a page and its children lets two
/// overlapping component operations race on it and crash (#2453). Per ADR-0014, a migrated
/// Web-layer I*Client implementation isolates each operation in its own DI child scope
/// (IServiceScopeFactory, see StudioSettingsClient) instead of constructor-injecting a
/// circuit-lifetime Scoped repository/handler/DbContext. This allowlist tracks clients not yet
/// migrated (#2454 tracks the rollout) — remove a name only once its class stops
/// constructor-injecting a circuit-lifetime dependency; do not add new names to it.
/// </summary>
public sealed class WebClientScopeIsolationGuardTests
{
    private static readonly HashSet<string> NotYetMigrated = new(StringComparer.Ordinal)
    {
        // CrmAdminClient migrated (#2168): it raced the circuit's CrmDbContext and the «Клієнти» cell's own
        // SafeLoadAsync swallowed the crash — so a studio with seven clients was told "Nobody joined in this
        // period." A degraded cell is worse than a broken one: it is calm, wrong, and believable.
        "ScheduleAdminClient", "StudioInstructorClient",
        "PublicScheduleClient", "StudentBookingClient", "BookingAdminClient", "EventDetailClient",
        "StudentMembershipClient", "PaymentAdminClient",
        // StudentPaymentMethodsClient migrated (#2583): it raced the circuit's CrmDbContext and crashed
        // /me/settings into the ErrorBoundary the moment the shell's init gained one more await.
        "StudentClient", "TrustReflectionClient",
        "PractitionerClient", "ProfileHeroClient", "HostPaymentClient", "HostCalendarClient",
        // TrustLedgerClient migrated (#2489): it raced the circuit's DbContext and crashed the ONLY place a
        // practitioner can see their own trust — found by looking at the surface, not by a test.
        "DiscoverClient", "CollaborationClient", "PractitionerScheduleClient",
        // PersonalNotificationsClient migrated (#2673): the header bell polls the unread count every 30s for
        // the life of the circuit, while NotificationsPage reads through the same client on that same
        // circuit — a timer aimed at the page, sharing one DbContext with it.
        "AttendanceAdminClient",
        "PublicContentClient", "PlatformContentAdminClient",
        "PublicPlatformContentClient",
        "TelegramAdminClient", "PaymentProviderConnectionsClient", "PrivacyRequestClient",
        "FollowClient",
    };

    private static readonly string[] CircuitLifetimeSuffixes = ["Repository", "Handler"];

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
            $"(#2454, ADR-0014): {string.Join("; ", offenders)}");
    }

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

    private static bool IsCircuitLifetimeDependency(Type type) =>
        CircuitLifetimeSuffixes.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal))
        || type.Name.Contains("DbContext", StringComparison.Ordinal);

    private static IEnumerable<Type> WebClientTypes() =>
        typeof(FlowOS.Web.Admin.IStudioSettingsClient).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Client", StringComparison.Ordinal))
            .Where(t => t.GetInterfaces().Any(i => i.Name.EndsWith("Client", StringComparison.Ordinal)));
}
