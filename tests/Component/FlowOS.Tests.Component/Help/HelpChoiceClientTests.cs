using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using FlowOS.Web.Help;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #13702 — the real client: which classes «Чим допомогти?» names, and when the mark may have a face.
public sealed class HelpChoiceClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Person = new(Guid.NewGuid());

    private readonly Guid _ended = Guid.NewGuid();
    private readonly Guid _series = Guid.NewGuid();
    private readonly SeriesDateRow _date = new(Guid.NewGuid(), Now.AddDays(2), Now.AddDays(2).AddHours(1), 3);
    private readonly List<EnrichedBookingDto> _upcoming = [];
    private readonly List<EnrichedBookingDto> _past = [];
    private readonly List<SlotOffer> _offers = [];
    private NextClass? _next;

    public HelpChoiceClientTests()
    {
        _past.Add(Booking(_ended, Now.AddDays(-5)));
        _offers.Add(new SlotOffer(_ended, _series, null));
    }

    [Fact]
    public async Task AfterAClassOfASeries_ItsNextOpenDateIsOfferedAgain()
    {
        var choice = await GetAsync();

        Assert.Equal(new HelpClass(_date.SlotId, "Guitar", _date.StartUtc), choice.Again);
        Assert.Null(choice.Next);
        Assert.True(choice.HasClasses);
        Assert.True(choice.Playful);
    }

    [Fact]
    public async Task WithNothingBooked_TheOfferIsTheOneOfTheFeed_AndWithABookingItIsTheSeries()
    {
        _next = new NextClass(Guid.NewGuid(), "Bass", Now.AddDays(4), "Guitar", "Ann", _ended, Now.AddDays(-5));
        Assert.Equal(new HelpClass(_next.SlotId, "Bass", _next.StartUtc), (await GetAsync()).Again);

        _upcoming.Add(Booking(Guid.NewGuid(), Now.AddDays(1)));
        Assert.Equal(_date.SlotId, (await GetAsync()).Again?.SlotId);
    }

    [Fact]
    public async Task APersonWithNoClasses_HasNoActionsOfTheirOwn_AndTheFace()
    {
        _past.Clear();
        Assert.Equal(new HelpChoice(null, null, HasClasses: false, Playful: true), await GetAsync());
    }

    [Fact]
    public async Task ThePersonsNextClassIsTheNearestOneThatIsOn()
    {
        var near = Booking(Guid.NewGuid(), Now.AddDays(1));
        _upcoming.AddRange([Booking(Guid.NewGuid(), Now.AddDays(3)), near, Booking(Guid.NewGuid(), Now.AddHours(2)) with { SlotCancelled = true }]);

        Assert.Equal(near.SlotId, (await GetAsync()).Next?.SlotId);
    }

    [Fact]
    public async Task ALaterDateOfTheSeriesAlreadyBooked_IsNotOfferedAgain()
    {
        var later = Booking(Guid.NewGuid(), Now.AddDays(9));
        _upcoming.Add(later);
        _offers.Add(new SlotOffer(later.SlotId, _series, null));

        Assert.Null((await GetAsync()).Again);
    }

    [Fact]
    public async Task AConfidentialOrASingleClass_IsNotOfferedAgain()
    {
        _offers[0] = new SlotOffer(_ended, _series, null) { Confidential = true };
        Assert.Null((await GetAsync()).Again);

        _offers[0] = new SlotOffer(_ended, _ended, null);
        Assert.Null((await GetAsync()).Again);
    }

    [Fact]
    public async Task ACancelledBookingOfThePast_IsNotTheLastClass()
    {
        _past[0] = _past[0] with { Status = "Cancelled" };
        var choice = await GetAsync();

        Assert.Null(choice.Again);
        Assert.False(choice.HasClasses);
    }

    [Theory]
    [InlineData("Unknown discipline")]
    [InlineData(null)]
    public async Task ADisciplineNobodyKnows_AheadOrJustPast_TakesTheFaceAway(string? discipline)
    {
        _upcoming.Add(Booking(Guid.NewGuid(), Now.AddDays(1)) with { Discipline = discipline });
        Assert.False((await GetAsync()).Playful);

        _upcoming.Clear();
        _past[0] = _past[0] with { Discipline = discipline };
        Assert.False((await GetAsync()).Playful);
    }

    private static EnrichedBookingDto Booking(Guid slot, DateTimeOffset start) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Studio", slot, "Guitar", start, start.AddHours(1), "Confirmed", start.AddDays(-1), null, null, Discipline: "Guitar");

    private Task<HelpChoice> GetAsync()
    {
        var bookings = Substitute.For<IStudentBookingClient>();
        bookings.GetUpcomingBookingsAsync(Person, Arg.Any<CancellationToken>()).Returns(_upcoming);
        bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns(_past);
        var offers = Substitute.For<ISlotOfferReader>();
        offers.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => _offers.Where(o => call.Arg<IReadOnlyCollection<Guid>>().Contains(o.SlotId)).ToList());
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([new DisciplineTaxonomyEntry("Guitar", "Wood")]);
        var dates = Substitute.For<ISeriesDatesClient>();
        dates.GetAsync(_ended, Arg.Any<CancellationToken>()).Returns([_date]);

        var reader = Substitute.For<INextClassReader>();
        reader.GetAsync(Person, Arg.Any<CancellationToken>()).Returns(_next);

        var services = new ServiceCollection().AddSingleton(bookings).AddSingleton(offers).AddSingleton(taxonomy).BuildServiceProvider();
        return new HelpChoiceClient(services.GetRequiredService<IServiceScopeFactory>(), dates, reader, new At(Now)).GetAsync(Person, CancellationToken.None);
    }

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
