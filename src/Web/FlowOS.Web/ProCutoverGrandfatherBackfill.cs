// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Web;

// One-time Pro cutover backfill (#3185, owner ruling 2026-07-21: time-boxed auto-trial). Shop (#3181),
// Gamification (#3182) and — since #4337 — connecting a payment provider are Pro-gated, so a studio that was
// already using any of them, but has no Pro subscription, is locked out of the surfaces it was using. This grants every such studio a Pro TRIAL so
// none is silently cut off; no Shop/Gamification data is ever touched, and a later downgrade only lapses
// the trial (access off, data preserved), per the owner ruling.
//
// It lives in the Web composition root because that is the ONLY layer permitted to see both the Platform
// subscription domain and the Shop/Gamification schemas at once — the same rule and shape as
// MigrationHistoryBackfill. The Platform module never references Shop/Gamification: "uses the feature" has
// no enablement flag in either module, it is simply the existence of tenant-scoped rows, so the
// enumeration is a raw cross-schema read here. The GRANT goes through the Platform domain
// (Subscription.StartTrial via GrandfatherProTrialHandler), so every invariant and the
// SubscriptionTrialStarted event fire exactly as for any other trial.
//
// Idempotent: the handler skips any subject that already has a subscription, so re-running on every boot
// grants nothing once the cutover has run. Remove once the cutover is well past and every pre-cutover
// studio has a subscription — tracked in #3185.
internal static class ProCutoverGrandfatherBackfill
{
    // The grandfather trial runway — the same 14-day length a fresh Pro trial gets (a composition decision,
    // owner-tunable): long enough to see the trial-expiry notice (#2858) and convert, short enough to stay a
    // genuine time-boxed trial rather than a permanent free tier.
    private static readonly TimeSpan TrialLength = TimeSpan.FromDays(14);

    // (schema, table) pairs where the mere existence of a tenant_id row means that studio uses the feature.
    // Every one is genuine adoption, not default-seeded: Shop products/orders and Gamification
    // achievements/points/rewards/grants are all created only by real host or client activity, and a payment
    // provider connection is a host typing a live merchant credential.
    //
    // #4337 added the payments row, and a new Pro gate MUST add its own: this list is what keeps a gate from
    // silently cutting off the studios already using the thing it now charges for. Without it a studio with a
    // live LiqPay/Monobank connection stays Free, so it cannot add a second provider — and, because Disconnect
    // writes a Disconnected row rather than restoring the connect form, cannot reconnect the one it has, with
    // no in-app path to Pro (PlanComparisonPage is a scaffold with no checkout, by design until #3184c).
    // The demo seed profile connects providers too, but that is dev-only; the reference profile that runs on
    // staging and production seeds no payment connection, so a row there is a real studio's own credential.
    private static readonly (string Schema, string Table)[] UsageTables =
    [
        ("shop", "products"),
        ("shop", "orders"),
        ("gamification", "achievements"),
        ("gamification", "point_transactions"),
        ("gamification", "rewards"),
        ("gamification", "reward_grants"),
        ("payments", "payment_provider_connections"),
    ];

    internal static async Task RunAsync(
        GamificationDbContext connectionSource,
        GrandfatherProTrialHandler handler,
        TimeProvider clock,
        CancellationToken cancellationToken = default)
    {
        // Any module context on the shared database works — used only for its connection string, not its model.
        var connectionString = connectionSource.Database.GetConnectionString()
            ?? throw new InvalidOperationException("GamificationDbContext has no connection string.");

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);

        var tenantIds = new HashSet<Guid>();
        foreach (var (schema, table) in UsageTables)
        {
            if (!await TableExistsAsync(conn, schema, table, cancellationToken))
                continue; // module not migrated in this database yet — nothing to read.
            await CollectTenantIdsAsync(conn, schema, table, tenantIds, cancellationToken);
        }

        if (tenantIds.Count == 0)
            return;

        var subjects = tenantIds
            .Select(id => SubscriptionSubject.Studio(new TenantId(id)))
            .ToList();

        await handler.GrantAsync(subjects, clock.GetUtcNow(), TrialLength, cancellationToken);
    }

    private static async Task CollectTenantIdsAsync(
        NpgsqlConnection conn, string schema, string table, HashSet<Guid> into, CancellationToken cancellationToken)
    {
        // schema/table come only from the compile-time UsageTables list — never user input, no injection risk.
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT DISTINCT tenant_id FROM {schema}.{table}";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var tenantId = reader.GetGuid(0);
            if (tenantId != Guid.Empty) // the platform sentinel is never a real studio subject.
                into.Add(tenantId);
        }
    }

    private static async Task<bool> TableExistsAsync(
        NpgsqlConnection conn, string schema, string table, CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = $1 AND table_name = $2
            )
            """;
        cmd.Parameters.AddWithValue(schema);
        cmd.Parameters.AddWithValue(table);
        return (bool)(await cmd.ExecuteScalarAsync(cancellationToken))!;
    }
}
