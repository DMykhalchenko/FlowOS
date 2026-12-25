// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #7338 / DEC-228 — against a REAL database because what is worth checking cannot be seen anywhere else: that the
// migration creates the table, that the teachers list survives as a uuid[] and not a mangled value, and that the
// one-row-per-(landlord, hall) rule is held by indexes — including the default row (no hall), where Postgres
// treats NULLs as distinct and a plain unique index would allow two.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentalTermsPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Landlord = TenantId.New();

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_terms_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static SetRentalTermsCommand Command(
        Guid? hallId, long hour = 35_000, IReadOnlyCollection<Guid>? freeFor = null, TenantId? landlord = null) =>
        new(landlord ?? Landlord, hallId, hour, 45_000, new TimeOnly(18, 30), 22 * 60, true, ConfirmationMode.Auto, 48,
            freeFor ?? [], RentalHours.AllDay, IsRentable: true);

    private async Task SetAsync(SetRentalTermsCommand command)
    {
        await using var ctx = new LeasingDbContext(Options());
        await new SetRentalTermsHandler(new RentalTermsRepository(ctx), new NoLimit(), new Halls(_halls), TimeProvider.System)
            .HandleAsync(command, CancellationToken.None);
    }

    [Fact]
    public async Task TheTermsRoundTrip_IncludingTheFreeForListAndTheEveningHour()
    {
        var teacherA = Guid.NewGuid();
        var teacherB = Guid.NewGuid();
        await SetAsync(Command(hallId: null, freeFor: [teacherA, teacherB]));

        await using var ctx = new LeasingDbContext(Options());
        var stored = await new RentalTermsRepository(ctx).FindExactAsync(Landlord, null, CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal(35_000, stored.HourPriceKopecks);
        Assert.Equal(new TimeOnly(18, 30), stored.EveningFrom);
        Assert.Equal(22 * 60, stored.EveningToMinutes);
        Assert.True(stored.WeekendAllDayEvening);
        Assert.Equal(ConfirmationMode.Auto, stored.Confirmation);
        Assert.Equal(48, stored.FreeCancelHours);
        Assert.Equal(new[] { teacherA, teacherB }.Order(), stored.FreeForActorIds.Order());
    }

    // Saving the form twice edits the one row; it never adds a second default.
    [Fact]
    public async Task SettingTheDefaultTwice_UpdatesTheSingleRow()
    {
        await SetAsync(Command(hallId: null, hour: 10_000));
        await SetAsync(Command(hallId: null, hour: 20_000));

        await using var ctx = new LeasingDbContext(Options());
        var row = await ctx.RentalTerms.SingleAsync(t => t.TenantId == Landlord);
        Assert.Equal(20_000, row.HourPriceKopecks);
    }

    // The control for the test above: it passes just as well if the handler never inserts at all, so the
    // database is asked directly whether it would have ACCEPTED a second default.
    [Fact]
    public async Task TheDatabaseRefusesASecondDefaultRowForOneStudio()
    {
        await SetAsync(Command(hallId: null));

        await using var ctx = new LeasingDbContext(Options());
        ctx.RentalTerms.Add(RentalTerms.Create(
            Landlord, null, 1, 1, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
    }

    [Fact]
    public async Task TheHostsMinimumRoundTrips_AndAnUpdateReplacesIt()
    {
        await SetAsync(Command(hallId: null) with { MinimumMinutes = 90 });

        await using (var ctx = new LeasingDbContext(Options()))
            Assert.Equal(90, (await new RentalTermsRepository(ctx).FindExactAsync(Landlord, null, CancellationToken.None))!.MinimumMinutes);

        await SetAsync(Command(hallId: null) with { MinimumMinutes = 30 });

        await using var again = new LeasingDbContext(Options());
        Assert.Equal(30, (await new RentalTermsRepository(again).FindExactAsync(Landlord, null, CancellationToken.None))!.MinimumMinutes);
    }

    [Fact]
    public async Task TheOwnScheduleSetting_RoundTrips_BothWays()
    {
        await SetAsync(Command(hallId: null) with { OwnScheduleWins = false });

        await using (var ctx = new LeasingDbContext(Options()))
            Assert.False((await new RentalTermsRepository(ctx).FindExactAsync(Landlord, null, CancellationToken.None))!.OwnScheduleWins);

        await SetAsync(Command(hallId: null) with { OwnScheduleWins = true });

        await using var again = new LeasingDbContext(Options());
        Assert.True((await new RentalTermsRepository(again).FindExactAsync(Landlord, null, CancellationToken.None))!.OwnScheduleWins);
    }

    [Fact]
    public async Task AHallsOwnRowWinsOverTheStudiosDefault_AndAnotherHallFallsBackToIt()
    {
        var hall = Guid.NewGuid();
        _halls.Add(hall);
        await SetAsync(Command(hallId: null, hour: 10_000));
        await SetAsync(Command(hallId: hall, hour: 99_000));

        await using var ctx = new LeasingDbContext(Options());
        var repo = new RentalTermsRepository(ctx);

        Assert.Equal(99_000, (await repo.ResolveAsync(Landlord, hall, CancellationToken.None))?.HourPriceKopecks);
        Assert.Equal(10_000, (await repo.ResolveAsync(Landlord, Guid.NewGuid(), CancellationToken.None))?.HourPriceKopecks);
    }

    // DEC-381 — the rules are the studio's: a hall row written from a form that carries OTHER rules is stored with the studio's, and what applies to the hall is its own price over them.
    [Fact]
    public async Task AHallRow_CarriesOnlyItsPrice_TheRulesAreTheStudios()
    {
        var hall = Guid.NewGuid();
        _halls.Add(hall);
        await SetAsync(Command(hallId: null, hour: 10_000) with { FreeCancelHours = 72, MinimumMinutes = 90, OwnScheduleWins = false });
        await SetAsync(Command(hallId: hall, hour: 99_000) with { FreeCancelHours = 6, MinimumMinutes = 30, OwnScheduleWins = true });

        await using var ctx = new LeasingDbContext(Options());
        var repo = new RentalTermsRepository(ctx);

        var storedHallRow = await repo.FindExactAsync(Landlord, hall, CancellationToken.None);
        Assert.Equal((72, 90, false), (storedHallRow!.FreeCancelHours, storedHallRow.MinimumMinutes, storedHallRow.OwnScheduleWins));

        var applies = await repo.ResolveAsync(Landlord, hall, CancellationToken.None);
        Assert.Equal(99_000, applies!.HourPriceKopecks);
        Assert.Equal((72, 90, false), (applies.FreeCancelHours, applies.MinimumMinutes, applies.OwnScheduleWins));

        // Changing a rule on the studio's row reaches the hall at once — there is one copy of it that is read.
        await SetAsync(Command(hallId: null, hour: 10_000) with { FreeCancelHours = 12 });
        await using var again = new LeasingDbContext(Options());
        Assert.Equal(12, (await new RentalTermsRepository(again).ResolveAsync(Landlord, hall, CancellationToken.None))!.FreeCancelHours);
    }

    [Fact]
    public async Task AnotherStudiosTermsAreNeverResolved()
    {
        await SetAsync(Command(hallId: null, hour: 10_000));

        await using var ctx = new LeasingDbContext(Options());
        var other = await new RentalTermsRepository(ctx).ResolveAsync(TenantId.New(), null, CancellationToken.None);

        Assert.Null(other);
    }

    // These tests are about persistence, not the plan: no limit, and any hall id is the studio's.
    private sealed class NoLimit : FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery
    {
        public int? NewStudioLimit(FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind) => null;

        public Task<int?> LimitAsync(TenantId tenant, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult<int?>(null);

        public Task<int?> LimitAsync(PlatformActorId actor, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult<int?>(null);
    }

    private readonly List<Guid> _halls = [];

    private sealed class Halls(List<Guid> halls) : FlowOS.Modules.Leasing.Application.Queries.IStudioHallDirectory
    {
        public Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>([.. halls]);
    }
}
