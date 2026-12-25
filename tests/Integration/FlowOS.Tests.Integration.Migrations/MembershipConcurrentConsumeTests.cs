using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// ADR-0029 / #8798 — two consumptions of DIFFERENT attendances against a membership with one visit left. The per-attendance
// unique index cannot see them; before the row version both loaded "1 left", both decremented, and one paid visit was spent
// twice with no error. Runs against a real server on purpose: the check is Postgres's xmin, which no in-memory provider has.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MembershipConcurrentConsumeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // A fixed instant, not the wall clock: the membership's term brackets it by years, so the test never ages out.
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_membership_concurrent_consume_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<(TenantId Tenant, MembershipId Id)> AMembershipWithOneVisitLeftAsync()
    {
        var tenant = TenantId.New();
        var membership = Membership.Create(
            tenant, MembershipClientId.New(), "Single", 1,
            Now.AddYears(-1), Now.AddYears(5));
        await using var ctx = new MembershipsDbContext(Options());
        ctx.Memberships.Add(membership);
        await ctx.SaveChangesAsync();
        return (tenant, membership.Id);
    }

    [Fact]
    public async Task TwoConsumptionsOfDifferentAttendances_TheSecondSaveIsRefused()
    {
        var (tenant, id) = await AMembershipWithOneVisitLeftAsync();

        await using var firstCtx = new MembershipsDbContext(Options());
        await using var secondCtx = new MembershipsDbContext(Options());
        var first = new MembershipRepository(firstCtx);
        var second = new MembershipRepository(secondCtx);

        var firstCopy = await first.FindAsync(id, tenant, CancellationToken.None);
        var secondCopy = await second.FindAsync(id, tenant, CancellationToken.None);
        Assert.True(firstCopy!.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
        Assert.True(secondCopy!.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));

        await first.SaveChangesAsync(CancellationToken.None);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => second.SaveChangesAsync(CancellationToken.None));

        Assert.Equal(MembershipConflict.Code, refused.Message);
        await using var check = new MembershipsDbContext(Options());
        var stored = await check.Memberships.SingleAsync(m => m.Id == id);
        Assert.Equal(0, stored.RemainingVisits);
        Assert.Single(stored.ConsumedVisits);
    }

    [Fact]
    public async Task TwoHandlersRacing_ForTheLastVisit_SpendItOnce()
    {
        var (tenant, id) = await AMembershipWithOneVisitLeftAsync();

        async Task<Exception?> ConsumeAsync()
        {
            await using var ctx = new MembershipsDbContext(Options());
            var handler = new ConsumeVisitHandler(new MembershipRepository(ctx));
            try
            {
                await handler.HandleAsync(new ConsumeVisitCommand(tenant, id, Guid.NewGuid(), Guid.NewGuid(), Today), CancellationToken.None);
                return null;
            }
            catch (InvalidOperationException ex)
            {
                return ex;
            }
        }

        var outcomes = await Task.WhenAll(ConsumeAsync(), ConsumeAsync());

        var loser = Assert.Single(outcomes, o => o is not null);
        Assert.Equal("membership.visits_exhausted", loser!.Message);
        await using var check = new MembershipsDbContext(Options());
        var stored = await check.Memberships.SingleAsync(m => m.Id == id);
        Assert.Equal(0, stored.RemainingVisits);
        Assert.Single(stored.ConsumedVisits);
    }

    // #8679 (2) — the SAME attendance drawn by two writers at once. The loser must not surface a raw DbUpdateException (the unique
    // index's 23505): the row version refuses its save, the command runs again from a fresh load and finds the draw already there,
    // which is the idempotent outcome. One visit is spent, nobody throws.
    [Fact]
    public async Task TwoHandlersRacing_ForTheSameAttendance_SpendOneVisitAndNeitherThrows()
    {
        var tenant = TenantId.New();
        var membership = Membership.Create(tenant, MembershipClientId.New(), "Pack of five", 5, Now.AddYears(-1), Now.AddYears(5));
        await using (var seed = new MembershipsDbContext(Options()))
        {
            seed.Memberships.Add(membership);
            await seed.SaveChangesAsync();
        }

        var attendance = Guid.NewGuid();
        var booking = Guid.NewGuid();

        async Task<Exception?> ConsumeAsync()
        {
            await using var ctx = new MembershipsDbContext(Options());
            var handler = new ConsumeVisitHandler(new MembershipRepository(ctx));
            try
            {
                await handler.HandleAsync(new ConsumeVisitCommand(tenant, membership.Id, attendance, booking, Today), CancellationToken.None);
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        var outcomes = await Task.WhenAll(ConsumeAsync(), ConsumeAsync());

        Assert.All(outcomes, o => Assert.Null(o));
        await using var check = new MembershipsDbContext(Options());
        var stored = await check.Memberships.SingleAsync(m => m.Id == membership.Id);
        Assert.Equal(4, stored.RemainingVisits);
        Assert.Single(stored.ConsumedVisits);
    }
}
