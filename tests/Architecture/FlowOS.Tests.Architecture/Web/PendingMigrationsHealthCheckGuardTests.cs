// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// FlowOS#4975 — the migration-state surface a prod deploy verifies against (flowos-ops#1636).
///
/// The guard shape is taken from <see cref="Workers.WorkerHeartbeatCoverageGuardTests"/> and for its
/// reason: that guard asserted tags while <c>/health/live</c> filtered on nothing, so it could not have
/// failed. These ask the ENDPOINTS' OWN predicates, not the registration's tags.
/// </summary>
public sealed class PendingMigrationsHealthCheckGuardTests : IDisposable
{
    private readonly ScopeGraphWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private HealthCheckRegistration MigrationsCheck() =>
        Assert.Single(
            _factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations,
            r => r.Tags.Contains("migrations"));

    /// <summary>
    /// A restart is the WORST available response to a missing migration: startup may apply it and thereby
    /// erase the evidence that it was ever missing. Failing readiness is nearly as bad — it pulls the
    /// instance out of rotation for something rotation cannot fix. Same argument health-checks.md already
    /// makes for the worker checks.
    /// </summary>
    [Fact]
    public void TheMigrationsCheckRunsOnItsOwnEndpointAndDeepButNeverOnLiveOrReady()
    {
        var check = MigrationsCheck();

        Assert.True(HealthCheckFilters.Migrations(check), "the check does not run on /health/migrations.");
        Assert.True(HealthCheckFilters.Deep(check), "the check does not run on /health/deep.");
        Assert.False(HealthCheckFilters.Live(check),
            "the check runs on /health/live, whose failure response is a container restart — which re-runs "
            + "startup and can erase the very evidence this check exists to preserve.");
        Assert.False(HealthCheckFilters.Ready(check),
            "the check runs on /health/ready, which would pull the instance out of rotation.");
    }

    /// <summary>
    /// The /health/migrations endpoint must not sweep in unrelated checks: a deploy step reading it needs
    /// "migrations are pending" to be the ONLY thing a red can mean.
    /// </summary>
    [Fact]
    public void TheMigrationsEndpointSelectsThatCheckAlone()
    {
        var onEndpoint = _factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations.Where(HealthCheckFilters.Migrations).ToList();

        Assert.Single(onEndpoint);
    }

    /// <summary>
    /// The coverage half. A context absent from the check's list is one the check says nothing about while
    /// still reporting Healthy — a silent gap, and the reason the type list is DISCOVERED rather than
    /// written out by hand. Measured against the contexts the composition root actually registers, so a
    /// module added tomorrow is covered on the day it is added.
    /// </summary>
    [Fact]
    public void EveryRegisteredDbContextIsCoveredByTheMigrationsCheck()
    {
        var check = _factory.Services.GetRequiredService<PendingMigrationsHealthCheck>();

        // The same population the production discovery walks, read from the captured collection rather
        // than restated — a second copy of the rule here would let the two drift and still agree.
        var registered = _factory.CapturedServices
            .Select(d => d.ServiceType)
            .Where(t => t.IsClass && !t.IsAbstract && typeof(DbContext).IsAssignableFrom(t))
            .Distinct()
            .ToList();
        Assert.NotEmpty(registered);

        var uncovered = registered.Except(check.ContextTypes)
            .Select(t => t.FullName!).OrderBy(n => n, StringComparer.Ordinal).ToList();

        Assert.True(uncovered.Count == 0,
            "These DbContexts are registered but absent from the pending-migrations check, so a migration "
            + "of theirs could be unapplied while /health/migrations reports Healthy:\n  "
            + string.Join("\n  ", uncovered));
    }

    /// <summary>
    /// Nothing measured is not a pass. Reporting Healthy on an empty context list would be this check
    /// failing in exactly the manner it exists to detect (AGENTS.md → Evidence: unknown is not a claim).
    /// </summary>
    [Fact]
    public async Task AnEmptyContextListIsUnhealthyRatherThanVacuouslyHealthy()
    {
        var check = new PendingMigrationsHealthCheck([], _factory.Services.GetRequiredService<IServiceScopeFactory>());

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    /// <summary>
    /// A context that cannot be read is UNKNOWN, not current. Degraded rather than Healthy, and the two
    /// are reported separately because they need different responses: "the deploy did not finish" versus
    /// "this check could not tell you".
    /// </summary>
    [Fact]
    public async Task AContextThatCannotBeReadIsDegradedNotHealthy()
    {
        // A context type that this provider cannot hand back, so the resolve inside the loop throws and
        // the catch routes it to `unreadable`. Deliberately NOT a purpose-built DbContext subclass: one
        // defined here was picked up by DomainEventOutboxGuardTests, which scans every DbContext type in
        // the assembly and correctly reported this fixture as a context that never maps the outbox. A
        // test double that makes another guard red is a defect in the double.
        using var provider = new ServiceCollection().BuildServiceProvider();

        var check = new PendingMigrationsHealthCheck(
            [typeof(DbContext)], provider.GetRequiredService<IServiceScopeFactory>());

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("UNKNOWN", result.Description);
    }

    /// <summary>
    /// The case the whole issue is about, and the one <see cref="CheckHealthAsync"/> cannot reach without a
    /// real database one migration behind. The migration ID must be IN THE MESSAGE: a bare "Unhealthy"
    /// sends the operator back to the host to find out which one, which is the thirty minutes.
    /// </summary>
    [Fact]
    public void APendingMigrationIsUnhealthyAndNamedInTheMessage()
    {
        var result = PendingMigrationsHealthCheck.Decide(
            contextsChecked: 18,
            pending: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["SchedulingDbContext"] = ["20260902090848_ScheduleSlotVenueOptional"],
            },
            unreadable: new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("20260902090848_ScheduleSlotVenueOptional", result.Description);
        Assert.Contains("SchedulingDbContext", result.Description);
    }

    /// <summary>
    /// A pending migration outranks an unreadable context: it is the actionable finding, and ranking the
    /// weaker signal first would bury it.
    /// </summary>
    [Fact]
    public void APendingMigrationOutranksAnUnreadableContext()
    {
        var result = PendingMigrationsHealthCheck.Decide(
            contextsChecked: 18,
            pending: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["ShopDbContext"] = ["20260902090848_Whatever"],
            },
            unreadable: new Dictionary<string, string>(StringComparer.Ordinal) { ["CrmDbContext"] = "NpgsqlException" });

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("20260902090848_Whatever", result.Description);
    }

    [Fact]
    public void EverythingCurrentIsHealthy()
    {
        var result = PendingMigrationsHealthCheck.Decide(
            contextsChecked: 18,
            pending: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal),
            unreadable: new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }
}
