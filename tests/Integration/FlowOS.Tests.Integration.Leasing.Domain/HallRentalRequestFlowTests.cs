// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #7337 / DEC-228 item 1, against a REAL database: the request lifecycle through the real handlers and repositories, the
// lease a confirmation creates, and the overlap rule. The one double is IHallWindowAvailability, which in production is
// answered from Scheduling by the Web layer; here it can be told to refuse so the handlers' reaction to a refusal is seen.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallRentalRequestFlowTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly Guid OtherHall = Guid.NewGuid();

    private string _connectionString = "";
    private readonly Availability _availability = new();
    private readonly Plan _plan = new();
    private readonly HallOrder _hallOrder = new();

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_rental_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static DateTimeOffset Start(int hours = 0) => DateTimeOffset.UtcNow.AddDays(3).Date.AddHours(10 + hours) is var d
        ? new DateTimeOffset(d, TimeSpan.Zero) : default;

    private async Task SetTermsAsync(ConfirmationMode mode, bool rentable = true, long hour = 35_000, Guid? hallId = null, RentalHours? hours = null, int minimumMinutes = RentalTerms.StepMinutes)
    {
        // The evening must lie inside the hours offered (DEC-284 D28-E1); these tests are about the hours, not the evening, so it takes the
        // whole span of a day and the two rates are equal anyway.
        var offered = (hours ?? RentalHours.AllDay).SpanOf(DayOfWeek.Monday);
        var eveningFrom = offered is { } span ? TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(span.FromMinutes)) : RentalTerms.DefaultEveningFrom;
        var eveningTo = offered?.ToMinutes ?? RentalHours.MinutesInDay;

        // DEC-381 — a hall is for rent by ITS OWN row; the studio's row carries the rules and never makes a hall rentable. So the rules go to the studio's row and the hall's row
        // carries the price and the rentability (a hall's row takes the rules from the studio's row when the handler writes it).
        await SetOneAsync(null, mode, rentable: false, hour, eveningFrom, eveningTo, hours, minimumMinutes);
        await SetOneAsync(hallId ?? Hall, mode, rentable, hour, eveningFrom, eveningTo, hours, minimumMinutes);
    }

    private async Task SetOneAsync(Guid? row, ConfirmationMode mode, bool rentable, long hour, TimeOnly eveningFrom, int eveningTo, RentalHours? hours, int minimumMinutes)
    {
        await using var ctx = new LeasingDbContext(Options());
        await new SetRentalTermsHandler(new RentalTermsRepository(ctx), _plan, new TheHall(_hallOrder), TimeProvider.System).HandleAsync(
            new SetRentalTermsCommand(
                Landlord, row, hour, hour, eveningFrom, eveningTo, false, mode, 24, [], hours ?? RentalHours.AllDay, IsRentable: rentable, MinimumMinutes: minimumMinutes),
            CancellationToken.None);
    }

    private async Task<HallRentalRequest> RequestAsync(DateTimeOffset start, int minutes = 90, PlatformActorId? by = null, TenantId? landlord = null, string? zone = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        return await new RequestHallRentalHandler(
            new HallRentalRequestRepository(ctx), new RentalTermsRepository(ctx), new HostLeaseRepository(ctx), _availability, new TheHall(_hallOrder), _plan, new EveryoneMayRequest(), TimeProvider.System)
            .HandleAsync(
                new RequestHallRentalCommand(landlord ?? Landlord, by ?? Teacher, Hall, start, start.AddMinutes(minutes), zone),
                CancellationToken.None);
    }

    private async Task ConfirmAsync(HallRentalRequestId id, TenantId? landlord = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        await new ConfirmHallRentalHandler(
            new HallRentalRequestRepository(ctx), new RentalTermsRepository(ctx), new HostLeaseRepository(ctx), _availability, new TheHall(_hallOrder), _plan, TimeProvider.System)
            .HandleAsync(new ConfirmHallRentalCommand(landlord ?? Landlord, id), CancellationToken.None);
    }

    private async Task<HallRentalRequest> ReloadAsync(HallRentalRequestId id)
    {
        await using var ctx = new LeasingDbContext(Options());
        return await ctx.HallRentalRequests.AsNoTracking().SingleAsync(r => r.Id == id);
    }

    private async Task<int> StoredCountAsync()
    {
        await using var ctx = new LeasingDbContext(Options());
        return await ctx.HallRentalRequests.AsNoTracking().CountAsync();
    }

    // DEC-379 — the host's minimum is read when the request is made: shorter is refused at the door and leaves no row; the minimum itself is taken.
    [Fact]
    public async Task ARequestShorterThanTheHostsMinimum_IsRefused_AndLeavesNoRow()
    {
        await SetTermsAsync(ConfirmationMode.Manual, minimumMinutes: 60);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start(), minutes: 30));

        Assert.Equal("hall_rental.window_below_minimum", ex.Message);
        Assert.Equal(0, await StoredCountAsync());

        var taken = await RequestAsync(Start(), minutes: 60);
        Assert.Equal(HallRentalStatus.Pending, taken.Status);
    }

    // #8008 — one live request per (hall, window, requester): asking again answers with the one already there.
    [Fact]
    public async Task AskingTwiceForTheSameWindow_IsOneRow_AndTheSameRequest()
    {
        await SetTermsAsync(ConfirmationMode.Manual);

        var first = await RequestAsync(Start());
        var second = await RequestAsync(Start());

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await StoredCountAsync());
    }

    [Fact]
    public async Task AskingAgainAfterTheHostSwitchedTheHallOff_StillAnswersWithTheRequestAlreadyThere()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var first = await RequestAsync(Start());
        await SetTermsAsync(ConfirmationMode.Manual, rentable: false);

        var second = await RequestAsync(Start());

        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task AskingAgainAfterAnAutoConfirmation_AnswersWithTheOwnConfirmedRequest_NotWindowTaken()
    {
        await SetTermsAsync(ConfirmationMode.Auto);
        var first = await RequestAsync(Start());

        var second = await RequestAsync(Start());

        Assert.Equal(HallRentalStatus.Confirmed, first.Status);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await StoredCountAsync());
    }

    [Fact]
    public async Task AskingAgainAfterTheRequestWasCancelled_IsANewRequest()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var first = await RequestAsync(Start());
        await CancelAsync(first.Id, RentalParty.Requester, Teacher);

        var second = await RequestAsync(Start());

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, await StoredCountAsync());
    }

    [Fact]
    public async Task AnotherRequesterForTheSameWindow_IsASecondRequest()
    {
        await SetTermsAsync(ConfirmationMode.Manual);

        var first = await RequestAsync(Start());
        var second = await RequestAsync(Start(), by: PlatformActorId.New());

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, await StoredCountAsync());
    }

    [Fact]
    public async Task AnOverlappingButDifferentWindowOfTheSameRequester_IsASecondRequest()
    {
        await SetTermsAsync(ConfirmationMode.Manual);

        var first = await RequestAsync(Start(), minutes: 90);
        var second = await RequestAsync(Start(), minutes: 120);

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public async Task TwoAsksAtTheSameMoment_AreOneRow()
    {
        await SetTermsAsync(ConfirmationMode.Manual);

        var both = await Task.WhenAll(RequestAsync(Start()), RequestAsync(Start()));

        Assert.Equal(both[0].Id, both[1].Id);
        Assert.Equal(1, await StoredCountAsync());
    }

    private static RentalHours EveryDay(int fromMinutes, int toMinutes) =>
        RentalHours.Of(Enumerable.Range(0, 7).Select(d => ((DayOfWeek)d, fromMinutes, toMinutes)));

    // DEC-362 B-2 — the hours are the condition of renting. Inside them the request stands; outside, or on a day with no span, it is
    // refused with the module-prefixed key and nothing is stored.
    [Fact]
    public async Task AWindowInsideTheRentalHours_IsAccepted()
    {
        await SetTermsAsync(ConfirmationMode.Manual, hours: EveryDay(9 * 60, 18 * 60));

        var request = await RequestAsync(Start(), minutes: 90);

        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(request.Id)).Status);
    }

    [Theory]
    [InlineData(-90)]
    [InlineData(480)]
    public async Task AWindowOutsideTheRentalHours_IsRefused_AndNothingIsStored(int shiftMinutes)
    {
        await SetTermsAsync(ConfirmationMode.Manual, hours: EveryDay(10 * 60, 12 * 60));
        var start = Start().AddMinutes(shiftMinutes);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(start, minutes: 90));

        Assert.Equal("hall_rental.window_outside_rentable_hours", ex.Message);
        await using var ctx = new LeasingDbContext(Options());
        Assert.Empty(await ctx.HallRentalRequests.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task AStudioThatStatedNoHours_OffersNothing()
    {
        await SetTermsAsync(ConfirmationMode.Manual, hours: RentalHours.Closed);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start()));

        Assert.Equal("hall_rental.window_outside_rentable_hours", ex.Message);
    }

    // The hours are read on the STUDIO's clock: 10:00-11:30 UTC is 13:00-14:30 in Kyiv in summer and 12:00-13:30 in winter, so
    // hours of 09:00-12:00 pass in UTC and are missed in Kyiv.
    [Fact]
    public async Task TheHoursAreReadOnTheStudiosClock()
    {
        await SetTermsAsync(ConfirmationMode.Manual, hours: EveryDay(9 * 60, 12 * 60));

        await RequestAsync(Start(), minutes: 90);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start(), minutes: 90, by: PlatformActorId.New(), zone: "Europe/Kyiv"));

        Assert.Equal("hall_rental.window_outside_rentable_hours", ex.Message);
    }

    [Fact]
    public async Task UnderManualTerms_TheRequestWaits_AndConfirmingCreatesTheLeaseAndTheSnapshot()
    {
        await SetTermsAsync(ConfirmationMode.Manual, hour: 35_000);
        var start = Start();

        var pending = await RequestAsync(start, minutes: 90);
        var stored = await ReloadAsync(pending.Id);
        Assert.Equal(HallRentalStatus.Pending, stored.Status);
        Assert.Null(stored.HostLeaseId);

        await ConfirmAsync(pending.Id);

        var confirmed = await ReloadAsync(pending.Id);
        Assert.Equal(HallRentalStatus.Confirmed, confirmed.Status);
        // 1.5 h at 350 ₴, all before the evening threshold: the figure of D18-C1.
        Assert.Equal(52_500, confirmed.PriceKopecks);
        await using var ctx = new LeasingDbContext(Options());
        var lease = await ctx.HostLeases.AsNoTracking().SingleAsync(l => l.Id == confirmed.HostLeaseId);
        Assert.Equal(HostLeaseStatus.Active, lease.Status);
        Assert.Equal(0, lease.RateKopecks);
        Assert.Equal(Teacher, lease.GranteeActorId);
        Assert.Equal(Hall, lease.HallId);
        Assert.Equal(start, lease.EffectiveFromUtc);
    }

    // Owner 2026-10-18: the half-hour grid binds NEW requests only. A request left Pending off the grid before the rule existed (the row
    // is moved off it in SQL, because the aggregate no longer lets one be made) is still confirmed, and priced by the minute.
    [Fact]
    public async Task AnOldPendingRequestOffTheGrid_IsStillConfirmed_AndPricedByTheMinute()
    {
        await SetTermsAsync(ConfirmationMode.Manual, hour: 35_000);
        var pending = await RequestAsync(Start(), minutes: 90);

        await using (var ctx = new LeasingDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlAsync(
                $"UPDATE leasing.hall_rental_requests SET window_start_utc = window_start_utc + interval '10 minutes', window_end_utc = window_end_utc + interval '10 minutes' WHERE id = {pending.Id.Value}");
        }

        var moved = await ReloadAsync(pending.Id);
        Assert.Equal(10, moved.WindowStartUtc.Minute);

        await ConfirmAsync(pending.Id);

        var confirmed = await ReloadAsync(pending.Id);
        Assert.Equal(HallRentalStatus.Confirmed, confirmed.Status);
        // 90 minutes at 350 ₴ an hour: the same figure as on the grid.
        Assert.Equal(52_500, confirmed.PriceKopecks);
    }

    // The other half of the same rule: a NEW request off the grid is refused at the door.
    [Fact]
    public async Task ANewRequestOffTheGrid_IsRefused_AndNothingIsStored()
    {
        await SetTermsAsync(ConfirmationMode.Manual);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start().AddMinutes(10), minutes: 60));

        Assert.Equal("hall_rental.window_not_on_step", ex.Message);
        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(0, await ctx.HallRentalRequests.CountAsync(r => r.TenantId == Landlord));
    }

    [Fact]
    public async Task UnderAutoTerms_TheRequestIsConfirmedAtOnce_WithItsLease()
    {
        await SetTermsAsync(ConfirmationMode.Auto);

        var request = await RequestAsync(Start());

        var stored = await ReloadAsync(request.Id);
        Assert.Equal(HallRentalStatus.Confirmed, stored.Status);
        Assert.NotNull(stored.HostLeaseId);
        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(1, await ctx.HostLeases.CountAsync(l => l.TenantId == Landlord));
    }

    // The control for the next test: the same hall, the same call, with terms that say it is for rent.
    [Fact]
    public async Task AHallThatIsNotForRent_CannotBeAskedFor()
    {
        var none = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start()));
        Assert.Equal("hall_rental.hall_not_rentable", none.Message);

        await SetTermsAsync(ConfirmationMode.Manual, rentable: false);
        var off = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start()));
        Assert.Equal("hall_rental.hall_not_rentable", off.Message);

        await SetTermsAsync(ConfirmationMode.Manual, rentable: true);
        Assert.Equal(HallRentalStatus.Pending, (await RequestAsync(Start())).Status);
    }

    [Fact]
    public async Task ASecondConfirmationOfAnOverlappingWindow_IsRefused_ButAbuttingWindowsBothConfirm()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var first = await RequestAsync(Start(0), minutes: 60);
        var overlapping = await RequestAsync(Start(0).AddMinutes(30), minutes: 60, by: PlatformActorId.New());
        var abutting = await RequestAsync(Start(0).AddMinutes(60), minutes: 60, by: PlatformActorId.New());

        await ConfirmAsync(first.Id);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ConfirmAsync(overlapping.Id));
        await ConfirmAsync(abutting.Id);

        Assert.Equal("hall_rental.window_taken", ex.Message);
        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(overlapping.Id)).Status);
        Assert.Equal(HallRentalStatus.Confirmed, (await ReloadAsync(abutting.Id)).Status);
    }

    // Under Auto the overlap is refused at the request itself, and nothing is left behind.
    [Fact]
    public async Task UnderAutoTerms_ARequestOverTakenWindow_IsRefused_AndLeavesNothing()
    {
        await SetTermsAsync(ConfirmationMode.Auto);
        await RequestAsync(Start(), minutes: 60);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RequestAsync(Start().AddMinutes(30), minutes: 60, by: PlatformActorId.New()));

        Assert.Equal("hall_rental.window_taken", ex.Message);
        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(1, await ctx.HallRentalRequests.CountAsync(r => r.TenantId == Landlord));
        Assert.Equal(1, await ctx.HostLeases.CountAsync(l => l.TenantId == Landlord));
    }

    // Scheduling says the studio's own class fills the window: nothing is stored.
    [Fact]
    public async Task WhenTheStudiosOwnClassFillsTheWindow_TheRequestIsRefused_AndNothingIsStored()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        _availability.Refuse = "schedule.hall_unavailable";

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start()));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(0, await ctx.HallRentalRequests.CountAsync(r => r.TenantId == Landlord));
    }

    // A class the studio put there AFTER the request was made is still caught at confirmation.
    [Fact]
    public async Task ConfirmationRechecksTheWindow_AgainstWhatHappenedSinceTheRequest()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var request = await RequestAsync(Start());
        _availability.Refuse = "schedule.hall_unavailable";

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ConfirmAsync(request.Id));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task TheSnapshotIsNotRepriced_WhenTheTermsChangeAfterConfirmation()
    {
        await SetTermsAsync(ConfirmationMode.Manual, hour: 35_000);
        var request = await RequestAsync(Start(), minutes: 60);
        await ConfirmAsync(request.Id);

        await SetTermsAsync(ConfirmationMode.Manual, hour: 90_000);

        Assert.Equal(35_000, (await ReloadAsync(request.Id)).PriceKopecks);
    }

    [Fact]
    public async Task Declining_LeavesNoLease()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var request = await RequestAsync(Start());
        await using (var ctx = new LeasingDbContext(Options()))
        {
            await new DeclineHallRentalHandler(new HallRentalRequestRepository(ctx), TimeProvider.System)
                .HandleAsync(new DeclineHallRentalCommand(Landlord, request.Id, "busy"), CancellationToken.None);
        }

        Assert.Equal(HallRentalStatus.Declined, (await ReloadAsync(request.Id)).Status);
        await using var check = new LeasingDbContext(Options());
        Assert.Equal(0, await check.HostLeases.CountAsync(l => l.TenantId == Landlord));
    }

    private async Task CancelAsync(HallRentalRequestId id, RentalParty by, PlatformActorId? caller = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        await new CancelHallRentalHandler(new HallRentalRequestRepository(ctx), new HostLeaseRepository(ctx), TimeProvider.System)
            .HandleAsync(new CancelHallRentalCommand(Landlord, id, by, caller, "changed_mind"), CancellationToken.None);
    }

    [Fact]
    public async Task CancellingAConfirmedRental_EndsTheLease_SoTheWindowIsFreeAgain()
    {
        await SetTermsAsync(ConfirmationMode.Auto);
        var request = await RequestAsync(Start());

        await CancelAsync(request.Id, RentalParty.Requester, Teacher);

        var stored = await ReloadAsync(request.Id);
        Assert.Equal(HallRentalStatus.Cancelled, stored.Status);
        await using var ctx = new LeasingDbContext(Options());
        var lease = await ctx.HostLeases.AsNoTracking().SingleAsync(l => l.Id == stored.HostLeaseId);
        Assert.Equal(HostLeaseStatus.Ended, lease.Status);
        // Free again: the same window can be requested and confirmed by someone else.
        Assert.Equal(HallRentalStatus.Confirmed, (await RequestAsync(Start(), by: PlatformActorId.New())).Status);
    }

    [Fact]
    public async Task OnlyTheRequesterMayCancelAsTheRequester()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var request = await RequestAsync(Start());

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CancelAsync(request.Id, RentalParty.Requester, PlatformActorId.New()));
        var nobody = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CancelAsync(request.Id, RentalParty.Requester));

        Assert.Equal("hall_rental.not_the_requester", stranger.Message);
        Assert.Equal("hall_rental.not_the_requester", nobody.Message);
        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(request.Id)).Status);
        // And the control: the requester themselves may.
        await CancelAsync(request.Id, RentalParty.Requester, Teacher);
        Assert.Equal(HallRentalStatus.Cancelled, (await ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task AnotherStudiosRequest_IsNotFoundForThisStudio()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var request = await RequestAsync(Start());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ConfirmAsync(request.Id, TenantId.New()));

        Assert.Equal("hall_rental.not_found", ex.Message);
        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task TheRequestersListCrossesStudios_TheStudiosListDoesNot()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var mine = await RequestAsync(Start(), by: Teacher);
        await RequestAsync(Start(5), by: PlatformActorId.New());

        await using var ctx = new LeasingDbContext(Options());
        var repo = new HallRentalRequestRepository(ctx);

        Assert.Equal(mine.Id, Assert.Single(await repo.ListForRequesterAsync(Teacher, CancellationToken.None)).Id);
        Assert.Equal(2, (await repo.ListForLandlordAsync(Landlord, CancellationToken.None)).Count);
        Assert.Empty(await repo.ListForLandlordAsync(TenantId.New(), CancellationToken.None));
    }

    // QA, review of #7867 — «no other confirmed request overlaps this window» is a read followed by a write. Under Auto terms several
    // teachers asking for the same hour at the same moment must end with exactly ONE confirmed rental and one lease, however the
    // reads interleave: the per-hall lock makes the decisions take turns. Each attempt has its own context, as in production, and
    // the attempts are released together; repeated, because a race that happens to lose once proves nothing.
    [Fact]
    public async Task ConcurrentAutoRequestsForTheSameWindow_ConfirmExactlyOne()
    {
        await SetTermsAsync(ConfirmationMode.Auto);
        const int Attempts = 8;

        for (var round = 0; round < 3; round++)
        {
            var start = Start(round * 3);
            using var gate = new ManualResetEventSlim(false);

            var tasks = Enumerable.Range(0, Attempts).Select(_ => Task.Run(async () =>
            {
                gate.Wait();
                try
                {
                    await RequestAsync(start, minutes: 60, by: PlatformActorId.New());
                    return true;
                }
                catch (InvalidOperationException ex) when (ex.Message == "hall_rental.window_taken")
                {
                    return false;
                }
            })).ToList();

            gate.Set();
            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, results.Count(confirmed => confirmed));
        }

        await using var ctx = new LeasingDbContext(Options());
        Assert.Equal(3, await ctx.HallRentalRequests.CountAsync(r => r.TenantId == Landlord && r.Status == HallRentalStatus.Confirmed));
        Assert.Equal(3, await ctx.HostLeases.CountAsync(l => l.TenantId == Landlord));
    }

    [Fact]
    public async Task APendingRequestWhoseWindowHasBegun_CannotBeConfirmed_AndGetsNoLease()
    {
        await SetTermsAsync(ConfirmationMode.Manual);
        var request = await RequestAsync(Start());
        await using (var ctx = new LeasingDbContext(Options()))
        {
            // The host answers after the window began: the clock moved on, the request did not.
            var late = new LateClock(Start().AddMinutes(5));
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new ConfirmHallRentalHandler(
                    new HallRentalRequestRepository(ctx), new RentalTermsRepository(ctx), new HostLeaseRepository(ctx), _availability, new TheHall(_hallOrder), _plan, late)
                    .HandleAsync(new ConfirmHallRentalCommand(Landlord, request.Id), CancellationToken.None));

            Assert.Equal("hall_rental.window_in_past", ex.Message);
        }

        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(request.Id)).Status);
        await using var check = new LeasingDbContext(Options());
        Assert.Equal(0, await check.HostLeases.CountAsync(l => l.TenantId == Landlord));
    }

    private sealed class LateClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Availability : IHallWindowAvailability
    {
        public string? Refuse { get; set; }

        public Task EnsureFreeAsync(
            TenantId landlordTenantId, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
            => Refuse is null ? Task.CompletedTask : throw new InvalidOperationException(Refuse);
    }

    // #7342 — a lowered quota stops new use and keeps confirmed requests. Two halls are for rent; the plan lapses to one.
    [Fact]
    public async Task AfterALapse_AConfirmedRentalSurvives_AndTheHallBeyondTheLimitTakesNoNewRequest()
    {
        _plan.Limit = null;
        // OtherHall is the older hall: under a limit of one, OtherHall is the one kept.
        await SetTermsAsync(ConfirmationMode.Manual, hallId: OtherHall);
        await Task.Delay(20);
        await SetTermsAsync(ConfirmationMode.Auto, hallId: Hall);
        var confirmed = await RequestAsync(Start());
        Assert.Equal(HallRentalStatus.Confirmed, confirmed.Status);

        _plan.Limit = 1;

        // The rental that was confirmed is untouched, and its lease is still active.
        var stored = await ReloadAsync(confirmed.Id);
        Assert.Equal(HallRentalStatus.Confirmed, stored.Status);
        await using (var ctx = new LeasingDbContext(Options()))
            Assert.Equal(HostLeaseStatus.Active, (await ctx.HostLeases.AsNoTracking().SingleAsync(l => l.Id == stored.HostLeaseId)).Status);

        // The hall beyond the limit takes no new request ...
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RequestAsync(Start(5), by: PlatformActorId.New()));
        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
        await using var check = new LeasingDbContext(Options());
        Assert.Equal(1, await check.HallRentalRequests.CountAsync(r => r.TenantId == Landlord));
    }

    // The control for the test above: the SAME hall, the same call, takes the request again once the plan allows it (Pro).
    [Fact]
    public async Task TheHallBeyondTheLimit_TakesRequestsAgain_WhenThePlanIsLiftedAgain()
    {
        _plan.Limit = null;
        await SetTermsAsync(ConfirmationMode.Manual, hallId: OtherHall);
        await Task.Delay(20);
        await SetTermsAsync(ConfirmationMode.Manual, hallId: Hall);

        _plan.Limit = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Start()));

        _plan.Limit = null;
        Assert.Equal(HallRentalStatus.Pending, (await RequestAsync(Start())).Status);
    }

    // Confirming a Pending request is new use too: a hall that fell beyond the limit while it waited cannot confirm it.
    [Fact]
    public async Task APendingRequest_OnAHallThatFellBeyondTheLimit_CannotBeConfirmed()
    {
        _plan.Limit = null;
        await SetTermsAsync(ConfirmationMode.Manual, hallId: OtherHall);
        await Task.Delay(20);
        await SetTermsAsync(ConfirmationMode.Manual, hallId: Hall);
        var pending = await RequestAsync(Start());

        _plan.Limit = 1;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ConfirmAsync(pending.Id));
        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
        Assert.Equal(HallRentalStatus.Pending, (await ReloadAsync(pending.Id)).Status);
    }

    // DEC-362 B-3 — the quota keeps the OLDEST HALL, not the one turned on first: Hall's terms were switched on before OtherHall's, yet the
    // older hall (the directory lists OtherHall first) keeps its place when the plan allows one.
    [Fact]
    public async Task UnderALoweredLimit_TheOlderHallIsKept_EvenIfItWasTurnedOnLater()
    {
        _plan.Limit = null;
        await SetTermsAsync(ConfirmationMode.Manual, hallId: Hall);
        await Task.Delay(20);
        await SetTermsAsync(ConfirmationMode.Manual, hallId: OtherHall);
        _plan.Limit = 1;

        Assert.Equal(HallRentalStatus.Pending, (await RequestForHallAsync(OtherHall)).Status);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestForHallAsync(Hall));
        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
    }

    // QA, review of #7869 — halls under ONE shared default row have the same «since». Which one a limit of 1 keeps must follow the
    // directory's own, stable order and not the random ids: the first listed is the kept one, whichever way round the two are listed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnderTheStudiosRules_TheKeptHallIsTheFirstTheDirectoryListsNotTheOneWithTheLowerId(bool reversed)
    {
        _plan.Limit = null;
        _hallOrder.Reversed = reversed;
        await SetDefaultTermsAsync();
        _plan.Limit = 1;
        var first = reversed ? Hall : OtherHall;
        var second = reversed ? OtherHall : Hall;

        Assert.Equal(HallRentalStatus.Pending, (await RequestForHallAsync(first)).Status);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestForHallAsync(second));
        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
    }

    // Both halls are for rent by their own rows (DEC-381); the studio's row carries the rules.
    private async Task SetDefaultTermsAsync()
    {
        await SetOneAsync(null, ConfirmationMode.Manual, rentable: false, 35_000, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, null, RentalTerms.StepMinutes);
        await SetOneAsync(Hall, ConfirmationMode.Manual, rentable: true, 35_000, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, null, RentalTerms.StepMinutes);
        await SetOneAsync(OtherHall, ConfirmationMode.Manual, rentable: true, 35_000, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, null, RentalTerms.StepMinutes);
    }

    private async Task<HallRentalRequest> RequestForHallAsync(Guid hall)
    {
        await using var ctx = new LeasingDbContext(Options());
        var start = Start();
        return await new RequestHallRentalHandler(
            new HallRentalRequestRepository(ctx), new RentalTermsRepository(ctx), new HostLeaseRepository(ctx), _availability,
            new TheHall(_hallOrder), _plan, new EveryoneMayRequest(), TimeProvider.System)
            .HandleAsync(new RequestHallRentalCommand(Landlord, Teacher, hall, start, start.AddMinutes(60)), CancellationToken.None);
    }

    // The plan: no limit unless a test sets one. A subject entitled to Pro has none (null).
    private sealed class Plan : FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery
    {
        public int? NewStudioLimit(FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind) => Limit;

        public int? Limit { get; set; }

        public Task<int?> LimitAsync(TenantId tenant, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult(Limit);

        public Task<int?> LimitAsync(PlatformActorId actor, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult(Limit);
    }

    // The studio's halls, oldest first (DEC-362 B-3): OtherHall is the older of the two, the one a lowered quota keeps; Reversed lists them the other way round.
    private sealed class HallOrder
    {
        public bool Reversed { get; set; }
    }

    // The two doors are the gate's own tests (HallRentalRequesterGateTests); these flows are about the rows.
    private sealed class EveryoneMayRequest : IHallRentalRequesterGate
    {
        public Task EnsureMayRequestAsync(PlatformActorId requester, TenantId landlordTenantId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class TheHall(HallOrder order) : IStudioHallDirectory
    {
        public Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>(order.Reversed ? [Hall, OtherHall] : [OtherHall, Hall]);
    }
}
