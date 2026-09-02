// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FlowOS.Web.Observability;

/// <summary>
/// Whether the running image has EF migrations its database has not applied.
/// <para>
/// FlowOS#4975, from the prod outage of 2026-09-02: an image carrying
/// <c>20260902090848_ScheduleSlotVenueOptional</c> started against a database one migration behind, and
/// every public studio page hitting <c>ScheduleSlotRepository</c> threw
/// <c>42703: column s.geo_location does not exist</c> for 30 minutes. Nothing detected it — a person did.
/// </para>
/// <para>
/// <c>/health/ready</c> could not have: it is <see cref="Microsoft.Extensions.DependencyInjection.EntityFrameworkCoreHealthChecksBuilderExtensions.AddDbContextCheck"/>
/// per context, which by default only calls <c>CanConnectAsync()</c>. The connection was healthy
/// throughout — only queries touching the absent column failed. The app is the only thing that knows the
/// real answer, and <c>GetPendingMigrationsAsync</c> is it.
/// </para>
/// </summary>
internal sealed class PendingMigrationsHealthCheck : IHealthCheck
{
    // Every registered DbContext type, discovered from the service collection rather than listed here.
    // A list would be a second place to remember: a new module's context would be absent from it and the
    // check would report Healthy while saying nothing about that module — the silent-coverage-gap shape
    // WorkerHeartbeatCoverageGuardTests exists to prevent for workers.
    private readonly IReadOnlyList<Type> contextTypes;
    private readonly IServiceScopeFactory scopeFactory;

    /// <summary>The contexts this check will ask about — read by the coverage guard, which fails when a
    /// registered DbContext is missing from it.</summary>
    internal IReadOnlyList<Type> ContextTypes => contextTypes;

    public PendingMigrationsHealthCheck(IReadOnlyList<Type> contextTypes, IServiceScopeFactory scopeFactory)
    {
        this.contextTypes = contextTypes;
        this.scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var pending = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var unreadable = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var type in contextTypes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // One child scope per context: in Blazor Server a DI scope is the circuit, and resolving
            // eighteen contexts on the caller's scope is the second-operation-on-this-context race of
            // #2453 (ADR-0014). The scope is disposed before the next context is read.
            await using var scope = scopeFactory.CreateAsyncScope();
            var name = type.Name;

            try
            {
                var db = (DbContext)scope.ServiceProvider.GetRequiredService(type);
                var migrations = await db.Database.GetPendingMigrationsAsync(cancellationToken);
                var list = migrations.ToList();
                if (list.Count > 0) pending[name] = list;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // An unreadable context is NOT a passing one. It is reported separately from a pending
                // migration because the two need different responses: one is "deploy did not finish",
                // the other is "this check could not tell you".
                unreadable[name] = ex.GetType().Name;
            }
        }

        return Decide(contextTypes.Count, pending, unreadable);
    }

    /// <summary>
    /// The verdict, separated from the IO that produced it. The interesting case — migrations pending —
    /// needs a real database to reach through <see cref="CheckHealthAsync"/>, so folding the decision into
    /// the loop would leave the one branch this check exists for untested. Same split as
    /// <c>StandRecreate.Decide</c> in flowos-ops, for the same reason.
    /// </summary>
    internal static HealthCheckResult Decide(
        int contextsChecked,
        IReadOnlyDictionary<string, IReadOnlyList<string>> pending,
        IReadOnlyDictionary<string, string> unreadable)
    {
        if (contextsChecked == 0)
            // Nothing was measured. Reporting Healthy here would be the defect this check exists to
            // catch, wearing the check's own uniform (AGENTS.md → Evidence: unknown is not a claim).
            return HealthCheckResult.Unhealthy(
                "no DbContext type was discovered, so nothing was asked about migrations — this is an unread state, not a current one");

        var data = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["contextsChecked"] = contextsChecked,
            ["pending"] = pending.ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.Ordinal),
            ["unreadable"] = unreadable.ToDictionary(u => u.Key, u => (object)u.Value, StringComparer.Ordinal),
        };

        if (pending.Count > 0)
        {
            // The migration IDs go in the MESSAGE, not only in `data`: this string is what the deploy step
            // and the log line show, and "Unhealthy" alone would send the operator back to the host to find
            // out which migration — the hunt that made 2026-09-02 take thirty minutes.
            var detail = string.Join("; ", pending.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => $"{p.Key}: {string.Join(", ", p.Value)}"));
            return HealthCheckResult.Unhealthy(
                $"{pending.Sum(p => p.Value.Count)} migration(s) shipped in this image are NOT applied to the database — {detail}", data: data);
        }

        // Reported only when nothing is pending: a known-missing migration is the more actionable finding,
        // and burying it under "some contexts were unreadable" would rank the weaker signal first.
        if (unreadable.Count > 0)
            return HealthCheckResult.Degraded(
                $"{unreadable.Count} of {contextsChecked} context(s) could not be read, so their migration state is UNKNOWN — {string.Join("; ", unreadable.OrderBy(u => u.Key, StringComparer.Ordinal).Select(u => $"{u.Key}: {u.Value}"))}", data: data);

        return HealthCheckResult.Healthy(
            $"all {contextsChecked} context(s) are current — no migration shipped in this image is unapplied", data);
    }
}
