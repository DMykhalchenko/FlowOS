// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #7342 / DEC-221 item 3 — turning a hall for rent may not take the studio's count of rentable halls past its plan's limit.
// Against a REAL database, through the real handler and repository: the count is over rows that persist, and «offered first»
// is the persisted RentableSince. The plan (IPlanQuotaQuery) and the studio's halls (IStudioHallDirectory) are the two doubles,
// because in production they are answered by Platform and Scheduling.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentalTermsQuotaTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid HallA = Guid.NewGuid();
    private static readonly Guid HallB = Guid.NewGuid();
    private static readonly Guid HallC = Guid.NewGuid();

    private string _connectionString = "";
    private readonly Plan _plan = new();
    private readonly Halls _halls = new() { Ids = { HallA, HallB, HallC } };

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_quota_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private async Task SetAsync(Guid? hall, bool rentable, long hour = 35_000, TenantId? studio = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        await new SetRentalTermsHandler(new RentalTermsRepository(ctx), _plan, _halls, TimeProvider.System).HandleAsync(
            new SetRentalTermsCommand(
                studio ?? Studio, hall, hour, hour, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, rentable),
            CancellationToken.None);
    }

    private static async Task AssertRefusedAsync(Task call)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => call);
        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
    }

    [Fact]
    public async Task AFreeStudio_MayOfferOneHall_AndNotASecond()
    {
        _plan.Limit = 1;
        await SetAsync(HallA, rentable: true);

        await AssertRefusedAsync(SetAsync(HallB, rentable: true));

        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(1, await ctx.RentalTerms.CountAsync(t => t.TenantId == Studio && t.IsRentable));
    }

    [Fact]
    public async Task AProStudio_HasNoLimit()
    {
        _plan.Limit = null;
        await SetAsync(HallA, rentable: true);
        await SetAsync(HallB, rentable: true);
        await SetAsync(HallC, rentable: true);

        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(3, await ctx.RentalTerms.CountAsync(t => t.TenantId == Studio && t.IsRentable));
    }

    [Fact]
    public async Task TurningAHallOff_FreesItsSlot()
    {
        _plan.Limit = 1;
        await SetAsync(HallA, rentable: true);
        await AssertRefusedAsync(SetAsync(HallB, rentable: true));

        await SetAsync(HallA, rentable: false);
        await SetAsync(HallB, rentable: true);

        await using var ctx = new LeasingDbContext(Options());
        var rentable = await ctx.RentalTerms.Where(t => t.TenantId == Studio && t.IsRentable).Select(t => t.HallId).ToListAsync();
        Assert.Equal([HallB], rentable);
    }

    // Saving the form again changes nothing about the count: the studio's own hall is not «a second one».
    [Fact]
    public async Task EditingARentableHall_WhileAtTheLimit_IsAllowed()
    {
        _plan.Limit = 1;
        await SetAsync(HallA, rentable: true, hour: 35_000);

        await SetAsync(HallA, rentable: true, hour: 50_000);

        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(50_000, (await ctx.RentalTerms.SingleAsync(t => t.TenantId == Studio && t.HallId == HallA)).HourPriceKopecks);
    }

    // After a lapse the studio is over the limit (three halls, limit one). It can still change a price or switch a hall OFF; it
    // cannot switch another ON. This is the «a lowered quota stops new use» half that Leasing owns on the terms side.
    [Fact]
    public async Task AfterALapse_AStudioOverTheLimit_MayEditAndTurnOff_ButNotTurnAnotherOn()
    {
        _plan.Limit = null;
        await SetAsync(HallA, rentable: true);
        await SetAsync(HallB, rentable: true);
        await SetAsync(HallC, rentable: false);
        _plan.Limit = 1;

        await SetAsync(HallA, rentable: true, hour: 40_000);
        await SetAsync(HallB, rentable: false);
        await AssertRefusedAsync(SetAsync(HallC, rentable: true));
    }

    // DEC-381 — the studio's row (no hall) carries the rules and NEVER makes a hall rentable: saved as «rentable» it is stored not for rent, counts no hall, and a hall
    // without a row of its own is not for rent (a hall made on any path cannot slip past the quota into the count).
    [Fact]
    public async Task TheStudiosRow_NeverCountsAHall_NorMakesOneRentable()
    {
        _plan.Limit = 1;

        await SetAsync(null, rentable: true);

        await using var ctx = new LeasingDbContext(Options());
        Assert.False((await ctx.RentalTerms.SingleAsync(t => t.TenantId == Studio && t.HallId == null)).IsRentable);
        var applies = await new RentalTermsRepository(ctx).ResolveAsync(Studio, HallA, CancellationToken.None);
        Assert.False(applies!.IsRentable);
        Assert.Equal(0, (await QuotaOfAsync()).Used);
    }

    [Fact]
    public async Task AnotherStudiosRentableHalls_DoNotCountAgainstThisOne()
    {
        _plan.Limit = 1;
        var other = TenantId.New();
        await SetAsync(HallA, rentable: true, studio: other);

        await SetAsync(HallB, rentable: true);

        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(1, await ctx.RentalTerms.CountAsync(t => t.TenantId == Studio && t.IsRentable));
    }

    [Fact]
    public async Task AHallThatIsNotTheStudios_IsRefused()
    {
        _plan.Limit = null;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(Guid.NewGuid(), rentable: true));

        Assert.Equal("schedule.hall_not_found", ex.Message);
    }

    // The moment a hall was turned for rent is persisted and is not moved by a later edit: the quota keeps the halls offered FIRST.
    [Fact]
    public async Task RentableSince_IsSetWhenTurnedOn_AndKeptAcrossEdits_AndClearedWhenOff()
    {
        _plan.Limit = null;
        await SetAsync(HallA, rentable: true, hour: 35_000);
        DateTimeOffset? first;
        await using (var ctx = new LeasingDbContext(Options()))
            first = (await ctx.RentalTerms.AsNoTracking().SingleAsync(t => t.HallId == HallA && t.TenantId == Studio)).RentableSince;
        Assert.NotNull(first);

        await Task.Delay(20);
        await SetAsync(HallA, rentable: true, hour: 36_000);
        await using (var ctx = new LeasingDbContext(Options()))
            Assert.Equal(first, (await ctx.RentalTerms.AsNoTracking().SingleAsync(t => t.HallId == HallA && t.TenantId == Studio)).RentableSince);

        await SetAsync(HallA, rentable: false);
        await using (var ctx = new LeasingDbContext(Options()))
            Assert.Null((await ctx.RentalTerms.AsNoTracking().SingleAsync(t => t.HallId == HallA && t.TenantId == Studio)).RentableSince);
    }

    // QA, review of #7869 — the count is read from a snapshot and the write follows. With a limit of 1 and nothing rentable yet, two
    // hosts (or two clicks) turning on two DIFFERENT halls at the same moment would each see a count of 0 and both pass. The studio's lock
    // makes them take turns: exactly one gets the slot. Each attempt has its own context, as in production, released together, and repeated
    // with fresh halls each round, because a race that happens to lose once proves nothing.
    [Fact]
    public async Task TwoDifferentHallsTurnedOnAtOnce_AtALimitOfOne_LeaveExactlyOneRentable()
    {
        _plan.Limit = 1;

        for (var round = 0; round < 4; round++)
        {
            var studio = TenantId.New();
            var halls = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
            foreach (var h in halls)
                _halls.Ids.Add(h);
            using var gate = new ManualResetEventSlim(false);

            var tasks = halls.Select(h => Task.Run(async () =>
            {
                gate.Wait();
                try
                {
                    await SetAsync(h, rentable: true, studio: studio);
                    return true;
                }
                catch (InvalidOperationException ex) when (ex.Message == "platform.quota_exceeded.rentable_halls")
                {
                    return false;
                }
            })).ToList();

            gate.Set();
            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, results.Count(allowed => allowed));
            await using var ctx = new LeasingDbContext(Options());
            Assert.Equal(1, await ctx.RentalTerms.CountAsync(t => t.TenantId == studio && t.IsRentable));
        }
    }

    private async Task<RentableHallQuotaDto> QuotaOfAsync(TenantId? studio = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        return await new GetRentableHallQuotaHandler(new RentalTermsRepository(ctx), _halls, _plan)
            .HandleAsync(new GetRentableHallQuotaQuery(studio ?? Studio), CancellationToken.None);
    }

    // #8126 — the row «Залів для оренди · 1 з 1» is read by the same arithmetic the guard counts by.
    [Fact]
    public async Task TheQuotaRead_ReportsTheLimitAndTheUsedCount_AtAndOverTheLimit()
    {
        _plan.Limit = 1;
        await SetAsync(HallA, rentable: true);

        var atLimit = await QuotaOfAsync();
        Assert.Equal(new RentableHallQuotaDto(1, 1), atLimit);
        Assert.False(atLimit.IsOver);

        _plan.Limit = 2;
        await SetAsync(HallB, rentable: true);
        _plan.Limit = 1;

        var over = await QuotaOfAsync();
        Assert.Equal(2, over.Used);
        Assert.True(over.IsOver);
    }

    [Fact]
    public async Task TheQuotaRead_ForAProStudio_HasNoLimit()
    {
        _plan.Limit = null;
        await SetAsync(HallA, rentable: true);
        await SetAsync(HallB, rentable: true);

        var quota = await QuotaOfAsync();

        Assert.Null(quota.Limit);
        Assert.Equal(2, quota.Used);
        Assert.False(quota.IsOver);
    }

    [Fact]
    public async Task TheQuotaRead_NeverCountsAnotherStudiosHalls()
    {
        _plan.Limit = 3;
        await SetAsync(HallA, rentable: true);

        Assert.Equal(0, (await QuotaOfAsync(TenantId.New())).Used);
    }

    [Fact]
    public async Task TheTermsRead_ReturnsTheHallsOwnRow_ElseTheStudiosRowNotForRent_ElseNone()
    {
        _plan.Limit = null;
        await using var ctx = new LeasingDbContext(Options());
        var read = new GetRentalTermsHandler(new RentalTermsRepository(ctx));
        Assert.Null(await read.HandleAsync(new GetRentalTermsQuery(Studio, HallA), CancellationToken.None));

        await SetAsync(null, rentable: true, hour: 30_000);
        var fallback = await read.HandleAsync(new GetRentalTermsQuery(Studio, HallA), CancellationToken.None);
        Assert.NotNull(fallback);
        Assert.False(fallback.IsOwnRow);
        Assert.Equal(30_000, fallback.HourPriceKopecks);
        Assert.False(fallback.IsRentable);

        await SetAsync(HallA, rentable: true, hour: 45_000);
        var own = await read.HandleAsync(new GetRentalTermsQuery(Studio, HallA), CancellationToken.None);
        Assert.NotNull(own);
        Assert.True(own.IsOwnRow);
        Assert.Equal(45_000, own.HourPriceKopecks);
        Assert.Equal(7, own.Hours.Count);
        Assert.Equal("Manual", own.Confirmation);
        Assert.Null(await read.HandleAsync(new GetRentalTermsQuery(TenantId.New(), HallA), CancellationToken.None));
    }

    private sealed class Plan : IPlanQuotaQuery
    {
        public int? NewStudioLimit(QuotaKind kind) => Limit;

        public int? Limit { get; set; } = 1;

        public Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult(Limit);

        public Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult(Limit);
    }

    private sealed class Halls : IStudioHallDirectory
    {
        public List<Guid> Ids { get; } = [];

        public Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>([.. Ids]);
    }
}
