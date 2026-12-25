using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #4000: ClearPreScopeAttemptLapseMarkers un-sets the attempt_lapsed_at markers #3988's unscoped sweep
// wrote on orders nobody subscribes to. The marker is a one-way door — Order.LapseWithoutAttempt returns
// early on a non-null value and the partial index hides the row from every future sweep — so a marker left
// behind is invisible to a subscriber added later.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ClearPreScopeAttemptLapseMarkersTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // The migration immediately preceding the clear — it adds attempt_lapsed_at, so the column exists and
    // can be seeded before the clear runs.
    private const string BeforeClearMigration = "20260812165759_AddOrderAttemptLapsedAt";

    private const string SubjectPrefix = "booking-";

    private static readonly DateTimeOffset MarkedAt = new(2026, 8, 12, 19, 24, 24, TimeSpan.Zero);
    private static readonly DateTimeOffset CreatedAt = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenantId = new(Guid.NewGuid());

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_clear_lapse_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    /// <summary>
    /// Asserts the property the migration exists to restore — that the sweep can SEE the order again —
    /// rather than the column value it happens to write. Reading it back through the repository's own query
    /// is what proves the one-way door reopened: a later change to that query's predicates, or to the
    /// partial index it rides, would re-close the door while the column still read NULL.
    /// </summary>
    [Fact]
    public async Task ClearMigration_ReopensTheStuckOrderToTheSweep_AndLeavesSettledAndVoidedOnesShut()
    {
        var stuck = Guid.NewGuid();
        var settled = Guid.NewGuid();
        var voided = Guid.NewGuid();
        var neverMarked = Guid.NewGuid();

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeClearMigration);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            // The residue: announced to nobody, still live and unsettled. Must become visible again.
            await SeedOrderAsync(ctx, stuck, MarkedAt);

            // Controls. Both carry a marker the migration must NOT clear, and each is invisible to the
            // sweep for a reason of its own — so if the UPDATE widened to every marked row, the assertions
            // below still could not tell. What makes them controls is the column read, further down.
            await SeedOrderAsync(ctx, settled, MarkedAt);
            await SeedPaymentAsync(ctx, settled);
            await SeedOrderAsync(ctx, voided, MarkedAt, voidedAt: MarkedAt);

            // Never announced at all: must stay NULL rather than be disturbed.
            await SeedOrderAsync(ctx, neverMarked, markedAt: null);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var verify = new PaymentsDbContext(Options()))
        {
            var sweepable = await new OrderRepository(verify)
                .GetUnattemptedAsync(
                    createdBefore: CreatedAt.AddDays(1),
                    subjectPrefixes: [SubjectPrefix],
                    take: 100,
                    CancellationToken.None);

            var reopened = sweepable.Select(o => o.Id.Value).ToList();

            // The row the migration reopened. This is the assertion that fails if the UPDATE does nothing.
            Assert.Contains(stuck, reopened);

            // Never marked, so always sweepable — it is here as the query's baseline. Without it an empty
            // result would look the same as a correct one for every OTHER assertion in this block.
            Assert.Contains(neverMarked, reopened);

            // Excluded on their own merits (settled / voided), whatever the marker says.
            Assert.DoesNotContain(settled, reopened);
            Assert.DoesNotContain(voided, reopened);

            // The column itself, for the two rows the sweep would exclude on other grounds anyway: the
            // migration must leave their markers standing rather than clear everything it can see.
            Assert.Null(await ReadMarkerAsync(verify, stuck));
            Assert.NotNull(await ReadMarkerAsync(verify, settled));
            Assert.NotNull(await ReadMarkerAsync(verify, voided));
            Assert.Null(await ReadMarkerAsync(verify, neverMarked));
        }
    }

    // The unmarked row OMITS attempt_lapsed_at rather than passing null for it: EF's raw-SQL parameter
    // builder has no store mapping for DBNull and refuses the whole command.
    private Task SeedOrderAsync(
        PaymentsDbContext ctx, Guid orderId, DateTimeOffset? markedAt, DateTimeOffset? voidedAt = null)
    {
        var subjectRef = $"{SubjectPrefix}{orderId}";

        if (markedAt is null)
            return ctx.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO payments.orders
                    (id, tenant_id, client_id, amount_due_kopecks, description, created_at, subject_refs)
                VALUES ({0}, {1}, {2}, 35000, 'seed', {3}, ARRAY[{4}])
                """,
                orderId, _tenantId.Value, Guid.NewGuid(), CreatedAt, subjectRef);

        if (voidedAt is null)
            return ctx.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO payments.orders
                    (id, tenant_id, client_id, amount_due_kopecks, description, created_at, subject_refs,
                     attempt_lapsed_at)
                VALUES ({0}, {1}, {2}, 35000, 'seed', {3}, ARRAY[{4}], {5})
                """,
                orderId, _tenantId.Value, Guid.NewGuid(), CreatedAt, subjectRef, markedAt.Value);

        return ctx.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO payments.orders
                (id, tenant_id, client_id, amount_due_kopecks, description, created_at, subject_refs,
                 attempt_lapsed_at, voided_at, void_reason)
            VALUES ({0}, {1}, {2}, 35000, 'seed', {3}, ARRAY[{4}], {5}, {6}, 'seed')
            """,
            orderId, _tenantId.Value, Guid.NewGuid(), CreatedAt, subjectRef, markedAt.Value, voidedAt.Value);
    }

    private Task SeedPaymentAsync(PaymentsDbContext ctx, Guid orderId) =>
        ctx.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO payments.payments
                (id, tenant_id, provider_order_ref, order_id, client_id, amount_kopecks, description,
                 status, kind, created_at)
            VALUES ({0}, {1}, {2}, {3}, {4}, 35000, 'seed', 0, 0, {5})
            """,
            Guid.NewGuid(), _tenantId.Value, $"ref-{orderId}", orderId, Guid.NewGuid(), CreatedAt);

    private static async Task<DateTimeOffset?> ReadMarkerAsync(PaymentsDbContext ctx, Guid orderId)
    {
        var markers = await ctx.Database
            .SqlQuery<DateTimeOffset?>(
                $"SELECT attempt_lapsed_at AS \"Value\" FROM payments.orders WHERE id = {orderId}")
            .ToListAsync();

        return Assert.Single(markers);
    }
}
