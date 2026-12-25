// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// «Шукаю», kind 3, the teacher's answer (D52-X63b, #12320) against real PostgreSQL: booking a series is one rental per occurrence, ALL OR NONE, in one transaction;
// booking answers the request and closes the other offers to it; declining ends only that offer.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallSeekOfferAnswerTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Zone = "Europe/Kyiv";

    private static readonly TenantId Host = TenantId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly Guid OtherHall = Guid.NewGuid();

    // A fixed anchor, so the class is not tied to the day it runs: the series starts ten days after it.
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Anchor = DateOnly.FromDateTime(Now.UtcDateTime);
    private static readonly TimeProvider Clock = new FixedClock(Now);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Availability _availability = new();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_answer_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();

        await SetTermsAsync(null, rentable: false);
        await SetTermsAsync(Hall, rentable: true);
        await SetTermsAsync(OtherHall, rentable: true);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private async Task SetTermsAsync(Guid? row, bool rentable, long hourKopecks = 30_000)
    {
        await using var ctx = new LeasingDbContext(Options());
        await new SetRentalTermsHandler(new RentalTermsRepository(ctx), new Plan(), new Halls(), TimeProvider.System).HandleAsync(
            new SetRentalTermsCommand(
                Host, row, hourKopecks, hourKopecks, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay,
                IsRentable: rentable),
            CancellationToken.None);
    }

    // Three Mondays, starting at least ten days ahead.
    private static DateOnly FirstMonday()
    {
        var date = Anchor.AddDays(10);
        while (date.DayOfWeek != DayOfWeek.Monday)
            date = date.AddDays(1);
        return date;
    }

    private async Task<(HallSeekRequestId Request, HallSeekOfferId Offer)> SeedAsync(Guid hall, PlatformActorId? teacher = null, HallSeekRequestId? requestId = null)
    {
        var owner = teacher ?? _teacher;
        await using var ctx = new LeasingDbContext(Options());
        var request = requestId is null
            ? HallSeekRequest.Publish(
                owner, new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)), new HallSeekPlace("kyiv", null),
                HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Now)
            : null;
        if (request is not null)
            ctx.HallSeekRequests.Add(request);

        var first = FirstMonday();
        var offer = HallSeekOffer.Offer(
            Host, requestId ?? request!.Id, owner, hall, HallSeekDays.Monday, new TimeOnly(19, 0), HallSeekDuration.OneAndHalfHours,
            first, first.AddDays(14), 45_000, Now);
        ctx.HallSeekOffers.Add(offer);
        await ctx.SaveChangesAsync();
        return (offer.RequestId, offer.Id);
    }

    private async Task<int> BookAsync(HallSeekOfferId offer, PlatformActorId? by = null)
    {
        await using var ctx = new LeasingDbContext(Options());
        return await new BookHallSeekOfferHandler(
            new HallSeekOfferRepository(ctx), new HallSeekRequestRepository(ctx), new HallRentalRequestRepository(ctx), new RentalTermsRepository(ctx),
            new HostLeaseRepository(ctx), _availability, new Halls(), new Plan(), Clock)
            .HandleAsync(new BookHallSeekOfferCommand(by ?? _teacher, offer.Value, Zone), CancellationToken.None);
    }

    [Fact]
    public async Task BookingASeries_ConfirmsOneRentalPerOccurrence_AnswersTheRequest_AndClosesTheOtherOffers()
    {
        var (request, offer) = await SeedAsync(Hall);
        var (_, sibling) = await SeedAsync(OtherHall, requestId: request);

        Assert.Equal(3, await BookAsync(offer));

        await using var read = new LeasingDbContext(Options());
        var rentals = await read.HallRentalRequests.AsNoTracking().Where(r => r.RequesterActorId == _teacher).OrderBy(r => r.WindowStartUtc).ToListAsync();
        Assert.Equal(3, rentals.Count);
        Assert.All(rentals, r => Assert.Equal(HallRentalStatus.Confirmed, r.Status));
        Assert.All(rentals, r => Assert.Equal(Hall, r.HallId));
        Assert.Equal(7, rentals[1].WindowStartUtc.Subtract(rentals[0].WindowStartUtc).Days);
        Assert.Equal(3, await read.HostLeases.AsNoTracking().CountAsync(l => l.HallId == Hall));
        Assert.Equal(HallSeekOfferStatus.Booked, (await read.HallSeekOffers.SingleAsync(o => o.Id == offer)).Status);
        Assert.Equal(HallSeekOfferStatus.Closed, (await read.HallSeekOffers.SingleAsync(o => o.Id == sibling)).Status);
        Assert.Equal(HallSeekStatus.Booked, (await read.HallSeekRequests.SingleAsync(r => r.Id == request)).Status);
    }

    [Fact]
    public async Task WhenOneOccurrenceCannotBeConfirmed_NothingIsSaved_AndTheOfferStaysOpen()
    {
        var (request, offer) = await SeedAsync(Hall);
        _availability.RefuseOn = FirstMonday().AddDays(7);

        var ex = await Assert.ThrowsAsync<HallSeekWindowTakenException>(() => BookAsync(offer));

        Assert.Equal("hall_seek_offer.window_taken", ex.Message);
        Assert.Equal(FirstMonday().AddDays(7), ex.Date);
        await using var read = new LeasingDbContext(Options());
        Assert.Equal(0, await read.HallRentalRequests.AsNoTracking().CountAsync(r => r.RequesterActorId == _teacher));
        Assert.Equal(0, await read.HostLeases.AsNoTracking().CountAsync(l => l.HallId == Hall));
        Assert.Equal(HallSeekOfferStatus.Offered, (await read.HallSeekOffers.SingleAsync(o => o.Id == offer)).Status);
        Assert.Equal(HallSeekStatus.Open, (await read.HallSeekRequests.SingleAsync(r => r.Id == request)).Status);

        // The hall lock was handed back: the same offer books once the window is free again.
        _availability.RefuseOn = null;
        Assert.Equal(3, await BookAsync(offer));
    }

    [Fact]
    public async Task WhenTheHostRaisedThePriceAfterTheOffer_NothingIsBooked_AndTheOfferStaysOpen()
    {
        var (request, offer) = await SeedAsync(Hall);
        await SetTermsAsync(Hall, rentable: true, hourKopecks: 40_000);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BookAsync(offer));

        Assert.Equal(DomainErrorCodes.HallSeekOffer.PriceRaised, ex.Message);
        await using var read = new LeasingDbContext(Options());
        Assert.Equal(0, await read.HallRentalRequests.AsNoTracking().CountAsync(r => r.RequesterActorId == _teacher));
        Assert.Equal(HallSeekOfferStatus.Offered, (await read.HallSeekOffers.SingleAsync(o => o.Id == offer)).Status);
        Assert.Equal(HallSeekStatus.Open, (await read.HallSeekRequests.SingleAsync(r => r.Id == request)).Status);
    }

    [Fact]
    public async Task AnotherTeacher_CannotBookTheOffer()
    {
        var (_, offer) = await SeedAsync(Hall);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BookAsync(offer, PlatformActorId.New()));

        Assert.Equal(DomainErrorCodes.HallSeekOffer.NotOffered, ex.Message);
    }

    [Fact]
    public async Task AnOfferAlreadyBooked_CannotBeBookedAgain()
    {
        var (_, offer) = await SeedAsync(Hall);
        await BookAsync(offer);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BookAsync(offer));

        Assert.Equal(DomainErrorCodes.HallSeekOffer.NotOffered, ex.Message);
    }

    [Fact]
    public async Task Declining_EndsOnlyThatOffer_AndTheRequestStaysOpenForOthers()
    {
        var (request, offer) = await SeedAsync(Hall);
        var (_, other) = await SeedAsync(OtherHall, requestId: request);

        await using (var ctx = new LeasingDbContext(Options()))
            await new DeclineHallSeekOfferHandler(new HallSeekOfferRepository(ctx), Clock)
                .HandleAsync(new DeclineHallSeekOfferCommand(_teacher, offer.Value), CancellationToken.None);

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(HallSeekOfferStatus.Declined, (await read.HallSeekOffers.SingleAsync(o => o.Id == offer)).Status);
        Assert.Equal(HallSeekOfferStatus.Offered, (await read.HallSeekOffers.SingleAsync(o => o.Id == other)).Status);
        Assert.Equal(HallSeekStatus.Open, (await read.HallSeekRequests.SingleAsync(r => r.Id == request)).Status);
        Assert.Equal(0, await read.HallRentalRequests.AsNoTracking().CountAsync(r => r.RequesterActorId == _teacher));
    }

    private sealed class Availability : IHallWindowAvailability
    {
        public DateOnly? RefuseOn { get; set; }

        public Task EnsureFreeAsync(TenantId landlordTenantId, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
            => RefuseOn is { } date && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startUtc, TimeZoneInfo.FindSystemTimeZoneById(Zone)).DateTime) == date
                ? throw new InvalidOperationException("hall_rental.window_taken")
                : Task.CompletedTask;
    }

    private sealed class Plan : IPlanQuotaQuery
    {
        public int? NewStudioLimit(QuotaKind kind) => null;

        public Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult<int?>(null);

        public Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult<int?>(null);
    }

    private sealed class Halls : IStudioHallDirectory
    {
        public Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>([OtherHall, Hall]);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
