using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Payments;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13678 — the real client over the real handler and feed source: what is offered after a class, and every case in which nothing is.
public sealed class WaiterHintClientTests
{
    // The feed source reads the wall clock for what is past, so «now» is the real one.
    private static readonly DateTimeOffset Now = TimeProvider.System.GetUtcNow();
    private static readonly PlatformActorId Person = new(Guid.NewGuid());

    private readonly Guid _ended = Guid.NewGuid();
    private readonly Guid _series = Guid.NewGuid();
    private readonly SeriesDateRow _next = new(Guid.NewGuid(), Now.AddDays(2), Now.AddDays(2).AddHours(1), 3);
    private readonly List<EnrichedBookingDto> _upcoming = [];
    private readonly List<SlotOffer> _offers = [];
    private readonly List<SeriesDateRow> _dates = [];
    private readonly List<PlatformHiddenBanner> _hidden = [];
    private PartFulfilment _fulfilment = PartFulfilment.Present;

    public WaiterHintClientTests()
    {
        _offers.Add(new SlotOffer(_ended, _series, null));
        _dates.Add(_next);
    }

    [Fact]
    public async Task AfterAClassOfASeries_TheNextOpenDateIsOffered()
    {
        _dates.Add(new SeriesDateRow(Guid.NewGuid(), Now.AddDays(9), Now.AddDays(9).AddHours(1), null));

        var hint = await GetAsync();

        Assert.NotNull(hint);
        Assert.Equal(_ended, hint.Ended.SlotId);
        Assert.Equal(_next.SlotId, hint.OfferSlotId);
        Assert.Equal(_next.StartUtc, hint.OfferStartUtc);
        Assert.Equal(FlowWaiterTone.Playful, hint.Tone);
    }

    [Fact]
    public async Task AnAbsentPerson_IsNotAsked()
    {
        _fulfilment = PartFulfilment.NotFulfilled;
        Assert.Null(await GetAsync());
    }

    [Fact]
    public async Task ASingleClass_HasNothingToOffer()
    {
        _offers[0] = new SlotOffer(_ended, _ended, null);
        Assert.Null(await GetAsync());
    }

    [Fact]
    public async Task AConfidentialClass_IsNeverMentioned()
    {
        _offers[0] = _offers[0] with { Confidential = true };
        Assert.Null(await GetAsync());
    }

    [Fact]
    public async Task ASeriesWithNoOpenDate_HasNothingToOffer()
    {
        _dates.Clear();
        Assert.Null(await GetAsync());
    }

    [Fact]
    public async Task ALaterDateOfTheSameSeriesAlreadyBooked_LeavesNothingToAsk()
    {
        var later = Booking(Guid.NewGuid(), Now.AddDays(9));
        _upcoming.Add(later);
        _offers.Add(new SlotOffer(later.SlotId, _series, null));
        Assert.Null(await GetAsync());

        _offers[1] = new SlotOffer(later.SlotId, Guid.NewGuid(), null);
        Assert.NotNull(await GetAsync());
    }

    [Fact]
    public async Task TheNextClassRowClosedForTheClass_KeepsTheHintSilentToo()
    {
        _hidden.Add(PlatformHiddenBanner.Create(Person, HiddenBannerKind.NextClass, _ended, null, Now.AddDays(-1)));

        Assert.Null(await GetAsync());

        _hidden[0] = PlatformHiddenBanner.Create(Person, HiddenBannerKind.NextClass, Guid.NewGuid(), null, Now.AddDays(-1));
        Assert.NotNull(await GetAsync());
    }

    [Fact]
    public async Task AHintClosedWithinThirtyDays_OnAnyDevice_KeepsItSilent()
    {
        _hidden.Add(PlatformHiddenBanner.Create(Person, HiddenBannerKind.WaiterHint, Guid.NewGuid(), null, Now.AddDays(-29)));
        Assert.Null(await GetAsync());

        _hidden[0] = PlatformHiddenBanner.Create(Person, HiddenBannerKind.WaiterHint, Guid.NewGuid(), null, Now.AddDays(-31));
        Assert.NotNull(await GetAsync());
    }

    [Fact]
    public async Task ADateTakenMeanwhile_IsNoLongerOpen()
    {
        var hint = (await GetAsync())!;
        Assert.True(await Client().IsStillOpenAsync(hint, CancellationToken.None));

        _dates[0] = _next with { SlotId = Guid.NewGuid() };
        Assert.False(await Client().IsStillOpenAsync(hint, CancellationToken.None));
    }

    private Task<WaiterHint?> GetAsync() => Client().GetAsync(Person, CancellationToken.None);

    private static EnrichedBookingDto Booking(Guid slot, DateTimeOffset start) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Studio", slot, "Guitar", start, start.AddHours(1), "Confirmed", start.AddDays(-1), null, null, Discipline: "Guitar");

    private WaiterHintClient Client()
    {
        var bookings = Substitute.For<IStudentBookingClient>();
        bookings.GetUpcomingBookingsAsync(Person, Arg.Any<CancellationToken>()).Returns(_ => _upcoming);
        bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([Booking(_ended, Now.AddHours(-2))]);

        var attendance = Substitute.For<ISlotAttendanceProjectionClient>();
        attendance.ForSlotsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, SlotAttendanceOutcome>
        {
            [_ended] = new(true, new Dictionary<Guid, PartFulfilment> { [Person.Value] = _fulfilment }),
        });

        var avatars = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatars.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string>());
        var payments = Substitute.For<IBookingPaymentMarkClient>();
        payments.ReadManyAsync(Arg.Any<IReadOnlyList<(TenantId, Guid, bool)>>(), Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentRead(new Dictionary<Guid, BookingPaymentMark>(), new Dictionary<Guid, BookingPaymentDue>()));

        var hidden = Substitute.For<IHiddenBannerRepository>();
        hidden.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns(_ => _hidden);
        var offers = Substitute.For<ISlotOfferReader>();
        offers.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => _offers.Where(o => call.Arg<IReadOnlyCollection<Guid>>().Contains(o.SlotId)).ToList());
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([new DisciplineTaxonomyEntry("Guitar", "Wood")]);
        var dates = Substitute.For<ISeriesDatesClient>();
        dates.GetAsync(_ended, Arg.Any<CancellationToken>()).Returns(_ => _dates);

        var services = new ServiceCollection()
            .AddSingleton(bookings).AddSingleton(attendance).AddSingleton(avatars).AddSingleton(payments)
            .AddSingleton(hidden).AddSingleton(offers).AddSingleton(taxonomy)
            .AddScoped<StudentCommitmentFeedSource>().AddScoped<GetHiddenBannersHandler>()
            .BuildServiceProvider();
        return new WaiterHintClient(services.GetRequiredService<IServiceScopeFactory>(), dates, new At(Now));
    }

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
