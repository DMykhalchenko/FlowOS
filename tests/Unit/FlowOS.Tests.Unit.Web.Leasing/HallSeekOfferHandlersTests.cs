// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #12320 layer 4 — a host's «Запропонувати зал»: the real aggregates and rental rules, doubles for the stores.
public sealed class HallSeekOfferHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private const string Zone = "Europe/Kyiv";

    private readonly IHallSeekRepository _requests = Substitute.For<IHallSeekRepository>();
    private readonly IHallSeekOfferRepository _offers = Substitute.For<IHallSeekOfferRepository>();
    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();
    private readonly IStudioHallDirectory _directory = Substitute.For<IStudioHallDirectory>();
    private readonly IHallWindowAvailability _availability = Substitute.For<IHallWindowAvailability>();
    private readonly TenantId _host = TenantId.New();
    private readonly Guid _hall = Guid.NewGuid();
    private readonly HallSeekRequest _request = HallSeekRequest.Publish(
        PlatformActorId.New(), new HallSeekWhen(HallSeekDays.Tuesday | HallSeekDays.Thursday, HallSeekPartsOfDay.Evening, null),
        new HallSeekPlace("kyiv", null), HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Now);

    public HallSeekOfferHandlersTests()
    {
        _requests.FindByIdAsync(_request.Id, Arg.Any<CancellationToken>()).Returns(_request);
        _directory.ListHallIdsAsync(_host, Arg.Any<CancellationToken>()).Returns([_hall]);
        UseTerms(Terms());
    }

    private RentalTerms Terms(bool rentable = true, RentalHours? hours = null) =>
        RentalTerms.Create(
            _host, _hall, 30_000, 50_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 48, [], hours ?? RentalHours.AllDay, rentable, Now);

    private void UseTerms(RentalTerms terms) =>
        _terms.ResolveAsync(_host, _hall, Arg.Any<CancellationToken>()).Returns(terms);

    private OfferHallToSeekRequestHandler Handler() => new(_requests, _offers, _terms, _directory, _availability, new FixedClock(Now));

    private OfferHallToSeekRequestCommand Command(HallSeekDays? days = null, string city = "kyiv") => new(
        _host, city, _request.Id.Value, _hall, days ?? (HallSeekDays.Tuesday | HallSeekDays.Thursday), new TimeOnly(19, 0),
        new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 31), Zone);

    private async Task Refused(string code, OfferHallToSeekRequestCommand command)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(command, CancellationToken.None));
        Assert.Equal(code, error.Message);
        await _offers.DidNotReceive().AddAsync(Arg.Any<HallSeekOffer>(), Arg.Any<CancellationToken>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Offer_IsAddedForTheHost_AtTheEveningTariff_AndCommitted()
    {
        var id = await Handler().HandleAsync(Command(), CancellationToken.None);

        // 19:00-20:30 is all evening: 1.5 h at 500 = 750 UAH.
        await _offers.Received(1).AddAsync(
            Arg.Is<HallSeekOffer>(o => o.Id.Value == id && o.TenantId == _host && o.RequestId == _request.Id && o.TeacherActorId == _request.TeacherActorId
                && o.HallId == _hall && o.QuotedKopecks == 75_000 && o.Occurrences().Count == 6),
            Arg.Any<CancellationToken>());
        await _offers.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Offer_ChecksEveryOccurrenceAgainstTheHallsWindows()
    {
        await Handler().HandleAsync(Command(), CancellationToken.None);

        await _availability.Received(6).EnsureFreeAsync(_host, _hall, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Offer_WhenAWindowIsTaken_IsRefusedAndWritesNothing()
    {
        _availability.EnsureFreeAsync(_host, _hall, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("hall_rental.window_taken")));

        await Refused("hall_rental.window_taken", Command());
    }

    [Fact]
    public async Task Offer_ForADayTheTeacherDidNotAsk_IsRefused() =>
        await Refused("hall_seek_offer.days_not_asked", Command(HallSeekDays.Tuesday | HallSeekDays.Friday));

    [Fact]
    public async Task Offer_ToARequestOfAnotherCity_IsRefused() =>
        await Refused("hall_seek_offer.city_mismatch", Command(city: "lviv"));

    [Fact]
    public async Task Offer_ToAClosedRequest_IsRefused()
    {
        _request.Withdraw(Now);

        await Refused("hall_seek.not_open", Command());
    }

    [Fact]
    public async Task Offer_OfAHallThatIsNotTheHosts_IsRefused()
    {
        _directory.ListHallIdsAsync(_host, Arg.Any<CancellationToken>()).Returns([Guid.NewGuid()]);

        await Refused("hall_rental.hall_not_rentable", Command());
    }

    [Fact]
    public async Task Offer_OfAHallNotForRent_IsRefused()
    {
        UseTerms(Terms(rentable: false));

        await Refused("hall_rental.hall_not_rentable", Command());
    }

    [Fact]
    public async Task Offer_OutsideTheRentableHours_IsRefused()
    {
        UseTerms(Terms(hours: RentalHours.Of([(DayOfWeek.Monday, 9 * 60, 22 * 60)])));

        await Refused("hall_rental.window_outside_rentable_hours", Command());
    }

    [Fact]
    public async Task Offer_ThatIsAlreadyLive_IsRefused()
    {
        _offers.FindLiveAsync(_host, _request.Id, _hall, Arg.Any<CancellationToken>()).Returns(
            HallSeekOffer.Offer(_host, _request.Id, _request.TeacherActorId, _hall, HallSeekDays.Tuesday, new TimeOnly(19, 0), HallSeekDuration.OneHour,
                new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15), 1, Now));

        await Refused("hall_seek_offer.already_offered", Command());
    }

    [Fact]
    public async Task ListDeclinedForHost_AnswersTheRequestsTheTeacherDeclined()
    {
        var offer = HallSeekOffer.Offer(_host, _request.Id, _request.TeacherActorId, _hall, HallSeekDays.Tuesday, new TimeOnly(19, 0), HallSeekDuration.OneHour,
            new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15), 50_000, Now);
        offer.Decline(Now);
        _offers.ListDeclinedAsync(_host, Arg.Any<IReadOnlyCollection<HallSeekRequestId>>(), Arg.Any<CancellationToken>()).Returns([offer]);

        var declined = await new ListDeclinedHallSeekRequestsForHostHandler(_offers)
            .HandleAsync(new ListHallSeekOffersForHostQuery(_host, [_request.Id.Value]), CancellationToken.None);

        Assert.Equal(_request.Id.Value, Assert.Single(declined));
    }

    // Two halls offered to one request are still one line for the host (D52-X63t).
    [Fact]
    public async Task ListClosedElsewhere_AnswersOneLinePerRequest_AtTheClocksInstant()
    {
        var offers = new[] { Guid.NewGuid(), Guid.NewGuid() }.Select(hall => HallSeekOffer.Offer(
            _host, _request.Id, _request.TeacherActorId, hall, HallSeekDays.Friday, new TimeOnly(18, 0), HallSeekDuration.OneHour,
            new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11), 50_000, Now)).ToList();
        _offers.ListClosedElsewhereAsync(_host, Now, Arg.Any<CancellationToken>()).Returns(offers);
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);

        var lines = await new ListHallSeeksClosedElsewhereHandler(_offers, clock)
            .HandleAsync(new ListHallSeeksClosedElsewhereQuery(_host), CancellationToken.None);

        var line = Assert.Single(lines);
        Assert.Equal(_request.TeacherActorId, line.Teacher);
        Assert.Equal(HallSeekDays.Friday, line.Days);
        Assert.Equal(new TimeOnly(18, 0), line.StartTime);
    }

    [Fact]
    public async Task ListForHost_AnswersTheHostsLiveOffers()
    {
        var offer = HallSeekOffer.Offer(_host, _request.Id, _request.TeacherActorId, _hall, HallSeekDays.Tuesday, new TimeOnly(19, 0), HallSeekDuration.OneHour,
            new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15), 50_000, Now);
        _offers.ListLiveAsync(_host, Arg.Any<IReadOnlyCollection<HallSeekRequestId>>(), Arg.Any<CancellationToken>()).Returns([offer]);

        var rows = await new ListHallSeekOffersForHostHandler(_offers)
            .HandleAsync(new ListHallSeekOffersForHostQuery(_host, [_request.Id.Value]), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(_request.Id.Value, row.RequestId);
        Assert.Equal(50_000, row.QuotedKopecks);
    }
}
