using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #3093 — THE IDEMPOTENCY OF TryConsumeVisit, PROVED ACROSS A RELOAD.
//
// This suite exists because the guarantee could not be tested where it was previously "covered".
// `DuplicateConsumption_IsPrevented` in FirstSlice.EventFlow is named an integration test and touches NO
// database: it calls the same in-memory instance twice. That assertion holds trivially inside one
// instance — and it stayed GREEN for the entire time the durability defect existed, because the set it
// was checking was a private HashSet that no mapping persisted and every reload emptied.
//
// A retry, or a redelivered event, arrives on a FRESH instance by definition. So the one scenario the
// idempotency exists to defend against was precisely the one the old test could not reach. Every check
// here therefore writes with one DbContext and reads back with ANOTHER.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MembershipConsumedVisitPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_membership_consume_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static Membership AMembership(TenantId tenant, int visits = 3) =>
        Membership.Create(
            tenant, MembershipClientId.New(), "Monthly", visits,
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

    // THE TEST THE OLD ONE COULD NOT BE. Consume, persist, drop the instance, load a fresh one, and try
    // the SAME attendance again — which is exactly what a redelivered event does.
    [Fact]
    public async Task ASecondConsumptionOfTheSameAttendance_IsRefusedAfterAReload()
    {
        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var attendanceId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        MembershipId id;

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var membership = AMembership(tenant);
            id = membership.Id;
            Assert.True(membership.TryConsumeVisit(attendanceId, bookingId, today, DateTimeOffset.UtcNow));
            ctx.Memberships.Add(membership);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var reloaded = await ctx.Memberships.SingleAsync(m => m.Id == id);

            // 2 of 3 left after the first consumption — and the reloaded instance must KNOW that.
            Assert.Equal(2, reloaded.RemainingVisits);

            var second = reloaded.TryConsumeVisit(attendanceId, bookingId, today, DateTimeOffset.UtcNow);

            Assert.False(second);
            Assert.Equal(2, reloaded.RemainingVisits);
        }
    }

    // The guard must not refuse a DIFFERENT attendance — a membership that can be drawn on once and never
    // again would pass every "is it idempotent" test and be useless.
    [Fact]
    public async Task ADifferentAttendance_StillDrawsAVisitAfterAReload()
    {
        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        MembershipId id;

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var membership = AMembership(tenant);
            id = membership.Id;
            membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), today, DateTimeOffset.UtcNow);
            ctx.Memberships.Add(membership);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var reloaded = await ctx.Memberships.SingleAsync(m => m.Id == id);
            var secondAttendance = Guid.NewGuid();

            Assert.True(reloaded.TryConsumeVisit(secondAttendance, Guid.NewGuid(), today, DateTimeOffset.UtcNow));

            await ctx.SaveChangesAsync();
            Assert.Equal(1, reloaded.RemainingVisits);

            // #3118 — this line used to stop at RemainingVisits, and that is the whole reason the suite
            // stayed green through #3114. The counter falling is not the guarantee; the RECORD is what
            // makes the fall idempotent, and it was never written on this exact path. Asserting the
            // counter and not the thing the counter's integrity depends on is the defect, not a shortcut.
            Assert.Equal(2, await RowCountAsync());
            Assert.Equal(1, await RowCountForAttendanceAsync(secondAttendance));
        }
    }

    // #3118 — THE PRODUCTION SHAPE, ON A REAL DATABASE.
    //
    // Every other test in this file seeds by consuming while the parent is still NEW and then calling
    // Add(): the parent is Added, EF cascades Added to its owned children, and the row inserts. That path
    // was never broken, which is precisely why this Postgres suite stayed GREEN for the entire life of
    // #3114. Production never does that — it LOADS an already-persisted membership, consumes, and saves,
    // and on that path EF classified the new child as Modified and emitted no SQL at all.
    //
    // #3117 fixed it, and its regression tests are correct but run on UseInMemoryDatabase, which enforces
    // no unique index and is not the store whose change-tracking behaviour is at issue. So until this
    // test, nothing asserted against Postgres that the production path writes a row.
    [Fact]
    public async Task AConsumptionOnAnAlreadyPersistedMembership_WritesItsRow()
    {
        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var attendanceId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        MembershipId id;

        // Persist FIRST, consume nothing. The membership is a plain existing row when the draw happens.
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var membership = AMembership(tenant);
            id = membership.Id;
            ctx.Memberships.Add(membership);
            await ctx.SaveChangesAsync();
        }

        Assert.Equal(0, await RowCountAsync());

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var reloaded = await ctx.Memberships.SingleAsync(m => m.Id == id);
            Assert.True(reloaded.TryConsumeVisit(attendanceId, Guid.NewGuid(), today, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }

        // Read the TABLE, not EF's view of it: the defect was EF emitting no statement, and a query that
        // goes through the same change tracker can be satisfied by what is merely in memory.
        Assert.Equal(1, await RowCountForAttendanceAsync(attendanceId));
    }

    // #3118 — the cross-membership refusal, in the production shape.
    //
    // `TheSameAttendanceCannotDrawFromTwoDifferentMemberships` below already proves the index fires, and
    // it passes today — but both of its memberships are NEW, so it exercises two INSERTs of a kind that
    // always worked. This asks the same question on the path production actually takes: two memberships
    // already in the database, each loaded and drawn on for one attendance.
    [Fact]
    public async Task TheSameAttendanceCannotDrawFromTwoMemberships_EvenWhenBothAlreadyExist()
    {
        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var attendanceId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        MembershipId firstId, secondId;

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var first = AMembership(tenant);
            var second = AMembership(tenant);
            firstId = first.Id;
            secondId = second.Id;
            ctx.Memberships.AddRange(first, second);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var first = await ctx.Memberships.SingleAsync(m => m.Id == firstId);
            Assert.True(first.TryConsumeVisit(attendanceId, Guid.NewGuid(), today, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var second = await ctx.Memberships.SingleAsync(m => m.Id == secondId);

            // The aggregate cannot see the other membership's row — its guard is over its OWN set — so
            // nothing in memory refuses this. Only the database can, and that is the point of the index.
            Assert.True(second.TryConsumeVisit(attendanceId, Guid.NewGuid(), today, DateTimeOffset.UtcNow));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            var postgres = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("23505", postgres.SqlState);
            Assert.Equal("ux_membership_consumed_visits_attendance", postgres.ConstraintName);
        }

        // And the refusal left exactly one draw standing, rather than none or two.
        Assert.Equal(1, await RowCountForAttendanceAsync(attendanceId));
    }

    /// <summary>Rows in the table itself — deliberately not through <c>MembershipsDbContext</c>.</summary>
    private async Task<long> RowCountAsync()
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM memberships.membership_consumed_visits", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> RowCountForAttendanceAsync(Guid attendanceId)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM memberships.membership_consumed_visits WHERE attendance_id = @a", connection);
        command.Parameters.AddWithValue("a", attendanceId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    // THE CROSS-MEMBERSHIP CASE, which the composite key alone does NOT cover.
    //
    // A client may hold several memberships at once — the (TenantId, ClientId) index is not unique — and
    // the owner's rule draws from whichever expires soonest. So a retry can legitimately resolve to a
    // DIFFERENT membership than the first attempt did, and a key of (membership, attendance) would happily
    // let each of them spend a visit for the same class. An attendance is one person at one class: it
    // draws at most one visit, from anyone. The unique index on attendance_id alone is what enforces that,
    // and this asserts the DATABASE refuses it rather than trusting the resolver to be deterministic.
    [Fact]
    public async Task TheSameAttendanceCannotDrawFromTwoDifferentMemberships()
    {
        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var attendanceId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var first = AMembership(tenant);
            first.TryConsumeVisit(attendanceId, Guid.NewGuid(), today, DateTimeOffset.UtcNow);
            ctx.Memberships.Add(first);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var second = AMembership(tenant);
            second.TryConsumeVisit(attendanceId, Guid.NewGuid(), today, DateTimeOffset.UtcNow);
            ctx.Memberships.Add(second);

            // The in-memory guard cannot see the other membership's row — only the database can.
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("23505", ((PostgresException)ex.InnerException!).SqlState); // unique_violation
        }
    }
}
