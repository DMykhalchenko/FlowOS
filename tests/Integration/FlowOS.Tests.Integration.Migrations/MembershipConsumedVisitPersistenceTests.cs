using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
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
public sealed class MembershipConsumedVisitPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_membership_consume_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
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

            Assert.True(reloaded.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), today, DateTimeOffset.UtcNow));

            await ctx.SaveChangesAsync();
            Assert.Equal(1, reloaded.RemainingVisits);
        }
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
