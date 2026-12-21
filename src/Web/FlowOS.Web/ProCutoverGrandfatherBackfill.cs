// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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

    // Where the mere existence of a row means that studio uses the feature — and, for each, the column
    // that names the studio. That column is NOT always `tenant_id`: since #4545 a payment provider
    // connection belongs to a SUBJECT (DEC-095/ADR-0019), so it names its owner as (owner_kind, owner_id)
    // and only a `Studio` row is a studio's adoption at all. A practitioner's own connection must not
    // grandfather any tenant — under hoteling it belongs to a person who may teach in several studios or
    // none (DEC-094).
    //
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
    private static readonly UsageSource[] UsageTables =
    [
        new("shop", "products", "tenant_id"),
        new("shop", "orders", "tenant_id"),
        new("gamification", "achievements", "tenant_id"),
        new("gamification", "point_transactions", "tenant_id"),
        new("gamification", "rewards", "tenant_id"),
        new("gamification", "reward_grants", "tenant_id"),
        new("payments", "payment_provider_connections", "owner_id", "owner_kind", "Studio"),
    ];

    // A raw cross-schema read has no compiler behind it: the columns above are a contract with six
    // migrations that nothing in this project checks. #4558 is what that costs — #4545 renamed
    // `payments.tenant_id` to `owner_id`, this file kept reading the old name, and the app CRASHED AT
    // STARTUP in a restart loop, taking staging down for hours over a one-time backfill that grants
    // trials. `TableExistsAsync` was the only guard and it answers a different question: a missing TABLE
    // is skipped, a missing COLUMN was fatal. So the column is checked too, and a source whose column has
    // moved on is skipped with a loud error rather than killing the host it runs in — a backfill is not
    // worth an outage, and the error names the exact (schema, table, column) to fix.
    // The filter is (column, value) rather than a SQL fragment so that both columns this source depends
    // on are named as data — ProCutoverGrandfatherBackfillSourceTests checks every one of them against the
    // mapped EF model, which is what turns this list back into a contract a build can verify.
    internal sealed record UsageSource(
        string Schema, string Table, string TenantColumn, string? FilterColumn = null, string? FilterValue = null);

    internal static IReadOnlyList<UsageSource> Sources => UsageTables;

    internal static async Task RunAsync(
        GamificationDbContext connectionSource,
        GrandfatherProTrialHandler handler,
        TimeProvider clock,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        // Any module context on the shared database works — used only for its connection, not its model.
        // The context's own connection, not a new one from its connection string: with a named data source the string carries no password.
        await connectionSource.Database.OpenConnectionAsync(cancellationToken);
        var tenantIds = new HashSet<Guid>();
        try
        {
            var conn = (NpgsqlConnection)connectionSource.Database.GetDbConnection();
            foreach (var source in UsageTables)
            {
                if (!await TableExistsAsync(conn, source.Schema, source.Table, cancellationToken))
                    continue; // module not migrated in this database yet — nothing to read.

                if (!await ColumnExistsAsync(conn, source.Schema, source.Table, source.TenantColumn, cancellationToken)
                    || (source.FilterColumn is { } filterColumn
                        && !await ColumnExistsAsync(conn, source.Schema, source.Table, filterColumn, cancellationToken)))
                {
                    logger.LogError(
                        "Pro cutover backfill: {Schema}.{Table} does not carry the column(s) this backfill reads ({Columns}) — the schema has moved on and this source is being SKIPPED. Studios that use only this feature will not be grandfathered until the list in ProCutoverGrandfatherBackfill is corrected (#4558).",
                        source.Schema, source.Table,
                        source.FilterColumn is null ? source.TenantColumn : $"{source.TenantColumn}, {source.FilterColumn}");
                    continue;
                }

                await CollectTenantIdsAsync(conn, source, tenantIds, cancellationToken);
            }
        }
        finally
        {
            await connectionSource.Database.CloseConnectionAsync();
        }

        if (tenantIds.Count == 0)
            return;

        var subjects = tenantIds
            .Select(id => SubscriptionSubject.Studio(new TenantId(id)))
            .ToList();

        await handler.GrantAsync(subjects, clock.GetUtcNow(), TrialLength, cancellationToken);
    }

    private static async Task CollectTenantIdsAsync(
        NpgsqlConnection conn, UsageSource source, HashSet<Guid> into, CancellationToken cancellationToken)
    {
        // schema/table/column/filter come only from the compile-time UsageTables list — never user input,
        // no injection risk.
        await using var cmd = conn.CreateCommand();
        var where = source.FilterColumn is null ? string.Empty : $" WHERE {source.FilterColumn} = '{source.FilterValue}'";
        cmd.CommandText = $"SELECT DISTINCT {source.TenantColumn} FROM {source.Schema}.{source.Table}{where}";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            // A practitioner's gamification rows carry tenant_id NULL by design (#8875) — not a studio's adoption.
            if (reader.IsDBNull(0))
                continue;

            var tenantId = reader.GetGuid(0);
            if (tenantId != Guid.Empty) // the platform sentinel is never a real studio subject.
                into.Add(tenantId);
        }
    }

    private static async Task<bool> ColumnExistsAsync(
        NpgsqlConnection conn, string schema, string table, string column, CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.columns
                WHERE table_schema = $1 AND table_name = $2 AND column_name = $3
            )
            """;
        cmd.Parameters.AddWithValue(schema);
        cmd.Parameters.AddWithValue(table);
        cmd.Parameters.AddWithValue(column);
        return (bool)(await cmd.ExecuteScalarAsync(cancellationToken))!;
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
