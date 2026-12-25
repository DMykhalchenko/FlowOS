// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #7388 / DEC-235 item 7, D18-H4..H6 — «Оплати → Оренда»: the landlord's charges with «чекає» and «отримано за місяць», the month read in the
// STUDIO's zone, paging, and the late-cancelled Due charge told apart from a plain one. Against a REAL database, because the sums, the month
// window and the ordering are SQL.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentChargeLandlordListTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Kyiv = "Europe/Kyiv";
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly HostLeaseId Lease = HostLeaseId.New();

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_list_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static DateTimeOffset At(int month, int day, int hour = 12, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    private static RentCharge Charge(long kopecks, DateTimeOffset recordedAt, TenantId? landlord = null) =>
        RentCharge.Record(landlord ?? Landlord, RentPayer.Practitioner(Teacher), Lease, $"slot-{Guid.NewGuid()}", kopecks, recordedAt);

    private async Task SaveAsync(params RentCharge[] charges)
    {
        await using var ctx = new LeasingDbContext(Options());
        ctx.RentCharges.AddRange(charges);
        await ctx.SaveChangesAsync();
    }

    private async Task<RentChargeListPage> ListAsync(
        RentChargeStatus? status = null, int? year = null, int? month = null, int skip = 0, int take = 50, TenantId? landlord = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        return await new ListRentChargesForLandlordHandler(new RentChargeRepository(ctx)).HandleAsync(
            new ListRentChargesForLandlordQuery(landlord ?? Landlord, status, year, month, Kyiv, skip, take), CancellationToken.None);
    }

    // «Чекає» is every Due charge whenever it arose; «отримано» is only what was settled in the month asked.
    [Fact]
    public async Task TheDueSumIsEveryDueCharge_AndTheSettledSumIsTheMonthsAlone()
    {
        var dueSeptember = Charge(10_000, At(9, 5));
        var dueOctober = Charge(25_000, At(10, 7));
        var settledOctober = Charge(40_000, At(10, 1)); settledOctober.Settle(At(10, 12));
        var settledSeptember = Charge(99_000, At(9, 1)); settledSeptember.Settle(At(9, 20));
        var waived = Charge(7_000, At(10, 2)); waived.Waive("goodwill", At(10, 3));
        await SaveAsync(dueSeptember, dueOctober, settledOctober, settledSeptember, waived);

        var page = await ListAsync(year: 2026, month: 10);

        Assert.Equal(35_000, page.DueTotalKopecks);
        Assert.Equal(40_000, page.SettledInMonthKopecks);
    }

    // #7462 (DEC-268, D25-O4) — the rent in «надійшло» is the Settled charges alone, counted once, by when they were settled, in the window [from, to): a Due, Waived or Cancelled
    // charge is no money, the window's end is exclusive, and another landlord's charge is not this one's.
    [Fact]
    public async Task TheRentOfAWindow_IsTheSettledChargesOfThisLandlordSettledInIt_AndNothingElse()
    {
        var inside = Charge(40_000, At(10, 1)); inside.Settle(At(10, 12));
        var alsoInside = Charge(5_000, At(10, 2)); alsoInside.Settle(At(10, 31, 23, 59));
        var onTheEnd = Charge(1_000, At(10, 2)); onTheEnd.Settle(At(11, 1, 0, 0));
        var before = Charge(99_000, At(9, 1)); before.Settle(At(9, 30));
        var due = Charge(25_000, At(10, 7));
        var waived = Charge(7_000, At(10, 2)); waived.Waive("goodwill", At(10, 3));
        var cancelled = Charge(3_000, At(10, 2)); cancelled.Cancel("hall-cancelled", At(10, 4));
        var another = Charge(88_000, At(10, 1), TenantId.New()); another.Settle(At(10, 12));
        await SaveAsync(inside, alsoInside, onTheEnd, before, due, waived, cancelled, another);

        await using var ctx = new LeasingDbContext(Options());
        var handler = new SumRentSettledForLandlordHandler(new RentChargeRepository(ctx));

        Assert.Equal(45_000, await handler.HandleAsync(new SumRentSettledForLandlordQuery(Landlord, At(10, 1, 0), At(11, 1, 0)), CancellationToken.None));
        Assert.Equal(0, await handler.HandleAsync(new SumRentSettledForLandlordQuery(Landlord, At(12, 1, 0), At(12, 31, 0)), CancellationToken.None));
    }

    // The month is the STUDIO's. In Kyiv (UTC+2 after the clocks went back) 21:30Z on the 31st is 23:30 on the 31st — October; 22:30Z is
    // 00:30 on the 1st — November. Read in UTC both would be October.
    [Fact]
    public async Task TheMonthIsReadInTheStudiosZone_NotUtc()
    {
        var lateOctober = Charge(10_000, At(10, 1)); lateOctober.Settle(At(10, 31, 21, 30));
        var earlyNovember = Charge(20_000, At(10, 1)); earlyNovember.Settle(At(10, 31, 22, 30));
        await SaveAsync(lateOctober, earlyNovember);

        var october = await ListAsync(year: 2026, month: 10);
        var november = await ListAsync(year: 2026, month: 11);

        Assert.Equal(10_000, october.SettledInMonthKopecks);
        Assert.Equal(20_000, november.SettledInMonthKopecks);
        Assert.Equal(lateOctober.Id, Assert.Single(october.Rows).Id);
        Assert.Equal(earlyNovember.Id, Assert.Single(november.Rows).Id);
    }

    // The boundary instants: the first instant of the month is in it, the last instant before it is not. In September Kyiv is still on summer
    // time (UTC+3), so 1 October 00:00 local is 30 September 21:00Z.
    [Fact]
    public async Task TheMonthWindowIsHalfOpen()
    {
        var first = Charge(1_000, At(9, 1)); first.Settle(At(9, 30, 21, 0));
        var lastBefore = Charge(2_000, At(9, 1)); lastBefore.Settle(At(9, 30, 20, 59));
        await SaveAsync(first, lastBefore);

        var october = await ListAsync(year: 2026, month: 10);
        var september = await ListAsync(year: 2026, month: 9);

        Assert.Equal(1_000, october.SettledInMonthKopecks);
        Assert.Equal(2_000, september.SettledInMonthKopecks);
    }

    [Fact]
    public async Task RowsAreNewestFirst_ByTheMomentTheyAreAbout_AndPaged()
    {
        var a = Charge(1_000, At(10, 1)); a.Settle(At(10, 10));
        var b = Charge(2_000, At(10, 2)); b.Settle(At(10, 20));
        var c = Charge(3_000, At(10, 3));
        var d = Charge(4_000, At(10, 4)); d.Cancel("in_time", At(10, 15));
        await SaveAsync(a, b, c, d);

        var all = await ListAsync();
        var first = await ListAsync(skip: 0, take: 2);
        var second = await ListAsync(skip: 2, take: 2);

        Assert.Equal(4, all.TotalRows);
        // About: b settled 20th, d cancelled 15th, a settled 10th, c recorded 3rd (Due: when it arose).
        Assert.Equal([b.Id, d.Id, a.Id, c.Id], all.Rows.Select(r => r.Id));
        Assert.Equal([b.Id, d.Id], first.Rows.Select(r => r.Id));
        Assert.Equal([a.Id, c.Id], second.Rows.Select(r => r.Id));
        Assert.Equal(4, first.TotalRows);
    }

    [Fact]
    public async Task AStatusFilter_KeepsOnlyThatStatus_AndTheFiguresStayTheLandlordsWhole()
    {
        var due = Charge(5_000, At(10, 1));
        var settled = Charge(6_000, At(10, 1)); settled.Settle(At(10, 5));
        await SaveAsync(due, settled);

        var onlyDue = await ListAsync(status: RentChargeStatus.Due);

        Assert.Equal(due.Id, Assert.Single(onlyDue.Rows).Id);
        Assert.Equal(5_000, onlyDue.DueTotalKopecks);
    }

    // The late-cancelled charge is still Due, and says so; a plain Due one does not.
    [Fact]
    public async Task ALateCancelledDueCharge_IsToldApartFromAPlainDueOne()
    {
        var plain = Charge(5_000, At(10, 1));
        var late = Charge(8_000, At(10, 2)); late.MarkLateCancelled("changed_mind", At(10, 9));
        await SaveAsync(plain, late);

        var rows = (await ListAsync(status: RentChargeStatus.Due)).Rows;

        var lateRow = rows.Single(r => r.Id == late.Id);
        var plainRow = rows.Single(r => r.Id == plain.Id);
        Assert.Equal(RentChargeStatus.Due, lateRow.Status);
        Assert.True(lateRow.IsLateCancelled);
        Assert.Equal(At(10, 9), lateRow.LateCancelledAt);
        Assert.Equal("changed_mind", lateRow.LateCancellationReasonCode);
        Assert.False(plainRow.IsLateCancelled);
    }

    [Fact]
    public async Task ASettledLateCancellation_KeepsItsMark_InTheList()
    {
        var charge = Charge(8_000, At(10, 2));
        charge.MarkLateCancelled("changed_mind", At(10, 9));
        charge.Settle(At(10, 12));
        await SaveAsync(charge);

        var row = Assert.Single((await ListAsync()).Rows);

        Assert.Equal(RentChargeStatus.Settled, row.Status);
        Assert.True(row.IsLateCancelled);
    }

    // Another studio's charges are not in this studio's rows, and not in its sums.
    [Fact]
    public async Task AnotherStudiosCharges_AreNeverInTheRowsOrTheFigures()
    {
        var mine = Charge(5_000, At(10, 1));
        var other = TenantId.New();
        var theirs = Charge(777_000, At(10, 1), other);
        var theirsSettled = Charge(555_000, At(10, 1), other); theirsSettled.Settle(At(10, 5));
        await SaveAsync(mine, theirs, theirsSettled);

        var page = await ListAsync(year: 2026, month: 10);

        Assert.Equal(mine.Id, Assert.Single(page.Rows).Id);
        Assert.Equal(5_000, page.DueTotalKopecks);
        Assert.Equal(0, page.SettledInMonthKopecks);
        Assert.Equal(0, (await ListAsync(landlord: TenantId.New())).TotalRows);
    }

    [Theory]
    [InlineData(2026, null, "rent_charge.month_incomplete")]
    [InlineData(null, 10, "rent_charge.month_incomplete")]
    [InlineData(2026, 13, "rent_charge.month_invalid")]
    [InlineData(1999, 10, "rent_charge.month_invalid")]
    public async Task AnIncompleteOrImpossibleMonth_IsRefused(int? year, int? month, string error)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ListAsync(year: year, month: month));
        Assert.Equal(error, ex.Message);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    [InlineData(0, 101)]
    public async Task AnImpossiblePage_IsRefused(int skip, int take)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ListAsync(skip: skip, take: take));
        Assert.Equal("rent_charge.page_invalid", ex.Message);
    }
}
