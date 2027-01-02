// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13836 — what the first-party API says can be done about a class the person has not booked, and how it would be settled; and the class it offers to come back to.
public sealed class OpenClassClientTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly Guid _space = Guid.NewGuid();
    private readonly IEventDetailClient _events = Substitute.For<IEventDetailClient>();
    private readonly IEventAccessClient _access = Substitute.For<IEventAccessClient>();
    private readonly IFamilyBookingClient _families = Substitute.For<IFamilyBookingClient>();
    private readonly IBookingContactClient _contacts = Substitute.For<IBookingContactClient>();
    private readonly FlowOS.Web.Telegram.ITelegramConnectClient _telegram = Substitute.For<FlowOS.Web.Telegram.ITelegramConnectClient>();

    public OpenClassClientTests()
    {
        _access.GetAsync(default, default, default).ReturnsForAnyArgs(EventAccessResult.Nothing);
        _families.GetAsync(default, default, default).ReturnsForAnyArgs((FamilyBooking?)null);
        _contacts.GetAsync(default, default, default, default).ReturnsForAnyArgs(BookingContactLine.None);
        _events.GetMyOfferAsync(default, default, default).ReturnsForAnyArgs((StudentSeatOfferDto?)null);
        _events.GetMyQueueEntryAsync(default, default, default).ReturnsForAnyArgs((StudentQueuedEntryDto?)null);
        _events.GetCouponOfferAsync(default, default, default).ReturnsForAnyArgs((CouponOffer?)null);
        _events.GetTrialEligibilityAsync(default, default, default).ReturnsForAnyArgs(TrialEligibility.None);
    }

    private EventDetailViewModel Class(long? price = null) => new(
        Guid.NewGuid(), "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), "Простір Дихання", _space, "Марія Бондар", Guid.NewGuid(), 10, 4, "BookingOpen", "Зала 1", price,
        CancellationWindow: TimeSpan.FromHours(12));

    private async Task<OpenClassDto?> Read(EventDetailViewModel? model)
    {
        _events.GetAsync(default, default).ReturnsForAnyArgs(model);
        return await new OpenClassClient(_events, _access, _families, _contacts, _telegram, new ClassSeriesDates(new EmptySeriesDatesClient(), new OffReleaseFlagGate(), NullLogger<ClassSeriesDates>.Instance), new StoppedClock(), NullLogger<OpenClassClient>.Instance)
            .GetAsync(_actor, model?.SlotId ?? Guid.NewGuid(), CancellationToken.None);
    }

    [Fact]
    public async Task NoSuchClass_AndADraft_AreNothing()
    {
        Assert.Null(await Read(null));
        Assert.Null(await Read(Class() with { Status = "Draft" }));
    }

    [Fact]
    public async Task AnOpenClass_CanBeBooked_AndSaysUntilWhenACancellationIsFree()
    {
        var model = Class();

        var open = await Read(model);

        Assert.Equal(OpenClassAction.Book, open!.Action);
        Assert.Equal(OpenClassPayment.None, open.Payment);
        Assert.Equal(model.StartUtc.AddHours(-12), open.FreeCancelUntilUtc);
        Assert.Null(open.OpensAtUtc);
    }

    public static TheoryData<string, OpenClassAction> Actions => new()
    {
        { "cancelled", OpenClassAction.None },
        { "started", OpenClassAction.None },
        { "leads", OpenClassAction.None },
        { "own", OpenClassAction.None },
        { "rents", OpenClassAction.None },
        { "runs-the-space", OpenClassAction.None },
        { "not-open-yet", OpenClassAction.None },
        { "full", OpenClassAction.Queue },
        { "individual-taken", OpenClassAction.None },
        { "seat-offered", OpenClassAction.TakeSeat },
        { "seat-offered-and-taken-by-another", OpenClassAction.Queue },
        { "waits", OpenClassAction.Waiting },
        { "no-space-not-open", OpenClassAction.None },
        { "no-space-full", OpenClassAction.None },
        { "family", OpenClassAction.BookOnWeb },
    };

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task WhatCanBeDone_FollowsTheClassAndThePerson(string which, OpenClassAction expected)
    {
        var model = Class(30000);
        var id = model.SlotId;
        if (which == "runs-the-space")
            _access.GetAsync(_actor, id, Arg.Any<CancellationToken>()).Returns(new EventAccessResult(PersonOccurrenceRoles.OwnSpace, EventView.Hidden));
        if (which.StartsWith("seat-offered", StringComparison.Ordinal))
            _events.GetMyOfferAsync(id, _actor, Arg.Any<CancellationToken>()).Returns(new StudentSeatOfferDto(Guid.NewGuid(), _space, id, Now.AddHours(1)));
        if (which is "waits")
            _events.GetMyQueueEntryAsync(id, _actor, Arg.Any<CancellationToken>()).Returns(new StudentQueuedEntryDto(Guid.NewGuid(), _space, "x", id, "x", model.StartUtc, model.EndUtc, 2));
        if (which == "family")
            _families.GetAsync(id, _actor, Arg.Any<CancellationToken>()).Returns(new FamilyBooking("Сімейний", 8, 8, false, true, []));

        var open = await Read(which switch
        {
            "cancelled" => model with { Status = "Cancelled" },
            "started" => model with { StartUtc = Now },
            "leads" => model with { InstructorActorId = _actor.Value },
            "own" => model with { OwnerActorId = _actor.Value },
            "rents" => model with { RentedOwnerActorId = _actor.Value },
            "not-open-yet" => model with { IsBookingOpen = false, BookingOpensAtUtc = Now.AddDays(1) },
            "full" or "seat-offered-and-taken-by-another" or "waits" => model with { Booked = 10 },
            "individual-taken" => model with { EventType = "Individual", Capacity = 1, Booked = 1 },
            "no-space-not-open" => model with { TenantId = null, IsBookingOpen = false },
            "no-space-full" => model with { TenantId = null, Booked = 10 },
            _ => model,
        });

        Assert.Equal(expected, open!.Action);
        Assert.Equal(which == "cancelled", open.IsCancelled);
        Assert.Equal(which == "not-open-yet", open.OpensAtUtc is not null);
        // Money is spoken of only where the booking is made in one press, or is waited for.
        Assert.Equal(expected is OpenClassAction.TakeSeat or OpenClassAction.Waiting, open.Payment != OpenClassPayment.None);
        Assert.Equal((expected == OpenClassAction.Waiting, expected == OpenClassAction.TakeSeat), (open.Queue is not null, open.Offer is not null));
    }

    // #14073 — the place, how the offer will come and what it will cost; a Telegram that cannot be read is a line left at «not connected», not a sheet that does not open.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APersonWhoWaits_IsToldTheirPlaceAndWhatItWillCost(bool telegramAnswers)
    {
        var model = Class(30000) with { Booked = 10 };
        var entry = new StudentQueuedEntryDto(Guid.NewGuid(), _space, "x", model.SlotId, "x", model.StartUtc, model.EndUtc, 2);
        _events.GetMyQueueEntryAsync(model.SlotId, _actor, Arg.Any<CancellationToken>()).Returns(entry);
        _events.HasUsableMembershipAsync(_space, model.SlotId, _actor, Arg.Any<CancellationToken>()).Returns(true);
        _events.GetMembershipVisitsLeftAfterAsync(_space, model.SlotId, _actor, Arg.Any<CancellationToken>()).Returns(new MembershipVisitsLeft(false, 4));
        if (telegramAnswers)
            _telegram.GetAsync(_space, _actor.Value, Arg.Any<CancellationToken>()).Returns(new FlowOS.Web.Telegram.TelegramConnectionDto(true, null));
        else
            _telegram.GetAsync(default, default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("no bot"));

        var open = await Read(model);

        Assert.Equal(new OpenClassQueue(entry.EntryId, 2, telegramAnswers, new MembershipVisitsLeft(false, 4)), open!.Queue);
        Assert.Equal(OpenClassPayment.Membership, open.Payment);
    }

    // #14075 — a hybrid class is booked here: the sheet asks the hall or online, and says the hall's seats and where the online half meets.
    [Fact]
    public async Task AHybridClass_IsBookedHere_WithTheHallsSeats_AndWhereItMeetsOnline()
    {
        var open = await Read(Class() with { Format = "Hybrid", Booked = 7, HallBooked = 4, MeetingProvider = "Zoom" });

        Assert.Equal((OpenClassAction.Book, 10, 4, "Zoom"), (open!.Action, open.Capacity, open.Booked, open.MeetingProvider));
        Assert.Null((await Read(Class() with { MeetingProvider = "Zoom" }))!.MeetingProvider);
    }

    // #14109 / DEC-233 — a full hall does not close a hybrid class: online is booked, there is no queue, an offered hall seat is gone; whoever already waits still does.
    [Theory]
    [InlineData(false, false, OpenClassAction.Book)]
    [InlineData(true, false, OpenClassAction.Book)]
    [InlineData(false, true, OpenClassAction.Waiting)]
    public async Task AHybridClassWithAFullHall_IsStillBooked(bool offered, bool waits, OpenClassAction expected)
    {
        var model = Class() with { Format = "Hybrid", Booked = 10, HallBooked = 10 };
        if (offered)
            _events.GetMyOfferAsync(model.SlotId, _actor, Arg.Any<CancellationToken>()).Returns(new StudentSeatOfferDto(Guid.NewGuid(), _space, model.SlotId, Now.AddHours(1)));
        if (waits)
            _events.GetMyQueueEntryAsync(model.SlotId, _actor, Arg.Any<CancellationToken>()).Returns(new StudentQueuedEntryDto(Guid.NewGuid(), _space, "x", model.SlotId, "x", model.StartUtc, model.EndUtc, 2));

        Assert.Equal(expected, (await Read(model))!.Action);
    }

    // #14071 — a teacher with no space: one press, the money at the place, and the phone is the teacher's to see. Nothing is asked of a space there is not.
    [Theory]
    [InlineData(35_000L, OpenClassPayment.AtThePlace)]
    [InlineData(null, OpenClassPayment.None)]
    public async Task AClassWithNoSpace_IsBookedInOnePress(long? price, OpenClassPayment payment)
    {
        _contacts.GetAsync(_actor, string.Empty, "Марія Бондар", Arg.Any<CancellationToken>()).Returns(new BookingContactLine(true, null, "Марія Бондар", AskPhone: false));

        var open = await Read(Class(price) with { TenantId = null, StudioName = string.Empty, Format = "Hybrid", Location = "Стрийський парк" });

        Assert.Equal((OpenClassAction.Book, payment), (open!.Action, open.Payment));
        Assert.Equal((null, "Марія Бондар", "Стрийський парк"), (open.PhoneSeenBySpace, open.PhoneSeenByTeacher, open.Address));
        await _events.DidNotReceiveWithAnyArgs().HasUsableMembershipAsync(default, default, default, default);
        await _families.DidNotReceiveWithAnyArgs().GetAsync(default, default, default);
    }

    [Theory]
    [InlineData(BookingPayFlow.OnlineRequired, OpenClassPayment.Online)]
    [InlineData(BookingPayFlow.Choice, OpenClassPayment.OnlineOrAtThePlace)]
    [InlineData(BookingPayFlow.StudioOnly, OpenClassPayment.AtThePlace)]
    public async Task APricedClass_SaysHowItIsPaid_AndTheCoupon(BookingPayFlow flow, OpenClassPayment expected)
    {
        _events.GetBookingPayFlowAsync(default, default).ReturnsForAnyArgs(flow);
        _events.GetCouponOfferAsync(default, default, default).ReturnsForAnyArgs(new CouponOffer(10, 27000));
        _events.HoldsNonCoveringMembershipAsync(default, default, default, default).ReturnsForAnyArgs(true);

        var open = await Read(Class(30000));

        Assert.Equal(expected, open!.Payment);
        Assert.Equal(27000, open.Coupon!.Value.PriceKopecks);
        Assert.True(open.MembershipNotCovering);
    }

    [Fact]
    public async Task AMembershipThatCovers_GoesBeforeTheFirstClass_AndTheMoney()
    {
        _events.HasUsableMembershipAsync(default, default, default, default).ReturnsForAnyArgs(true);
        _events.GetTrialEligibilityAsync(default, default, default).ReturnsForAnyArgs(new TrialEligibility(true, false, false));

        var open = await Read(Class(30000));

        Assert.Equal(OpenClassPayment.Membership, open!.Payment);
        Assert.False(open.MembershipNotCovering);
        Assert.Null(open.Coupon);
    }

    [Theory]
    [InlineData(false, 0, OpenClassPayment.FirstFree)]
    [InlineData(true, 15000, OpenClassPayment.Online)]
    public async Task AFirstClass_IsFree_OrHasItsOwnPrice_AndTakesNoCoupon(bool discounted, long first, OpenClassPayment expected)
    {
        _events.GetTrialEligibilityAsync(default, default, default).ReturnsForAnyArgs(new TrialEligibility(true, false, discounted, discounted ? 15000 : null));
        _events.GetBookingPayFlowAsync(default, default).ReturnsForAnyArgs(BookingPayFlow.OnlineRequired);
        _events.GetCouponOfferAsync(default, default, default).ReturnsForAnyArgs(new CouponOffer(10, 27000));

        var open = await Read(Class(30000));

        Assert.Equal(expected, open!.Payment);
        Assert.Equal(first, open.FirstPriceKopecks);
        Assert.Null(open.Coupon);
    }

    [Fact]
    public async Task WhoWillSeeThePhone_IsSaid_AndAReadThatFailsLeavesTheSheet()
    {
        _contacts.GetAsync(default, default, default, default).ReturnsForAnyArgs(new BookingContactLine(true, "Простір Дихання", "Марія Бондар", false));
        var told = await Read(Class());
        Assert.Equal(("Простір Дихання", "Марія Бондар"), (told!.PhoneSeenBySpace, told.PhoneSeenByTeacher));

        _contacts.GetAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new TimeoutException());
        var quiet = await Read(Class());
        Assert.Equal(OpenClassAction.Book, quiet!.Action);
        Assert.Null(quiet.PhoneSeenBySpace);
    }

    private static NextClass Offer() => new(Guid.NewGuid(), "Vinyasa flow", Now.AddDays(2), null, "Марія Бондар", Guid.NewGuid(), Now.AddDays(-1));

    private static (NextClassClient Client, IHiddenBannerClient Hidden) NextClient(NextClass? offer, bool on, params HiddenBannerDto[] closed)
    {
        var reader = Substitute.For<INextClassReader>();
        reader.GetAsync(default, default).ReturnsForAnyArgs(offer);
        var hidden = Substitute.For<IHiddenBannerClient>();
        hidden.GetAsync(default, default).ReturnsForAnyArgs(closed);
        var gate = Substitute.For<IReleaseFlagGate>();
        gate.IsEnabled(ReleaseFlags.FeedNextClass).Returns(on);
        return (new NextClassClient(reader, hidden, gate), hidden);
    }

    [Fact]
    public async Task TheNextClass_IsOffered_OnlyWithItsFlag_AndUntilItWasClosed()
    {
        var offer = Offer();

        Assert.Equal(offer, await NextClient(offer, on: true).Client.GetAsync(_actor, CancellationToken.None));
        Assert.Null(await NextClient(offer, on: false).Client.GetAsync(_actor, CancellationToken.None));
        foreach (var kind in new[] { HiddenBannerKind.NextClass, HiddenBannerKind.WaiterHint })
            Assert.Null(await NextClient(offer, true, new HiddenBannerDto(kind, offer.AfterSlotId, null)).Client.GetAsync(_actor, CancellationToken.None));
        // Another ended class was closed: this offer stands.
        Assert.NotNull(await NextClient(offer, true, new HiddenBannerDto(HiddenBannerKind.NextClass, Guid.NewGuid(), null)).Client.GetAsync(_actor, CancellationToken.None));
    }

    [Fact]
    public async Task Hiding_KeepsOnlyTheOfferThatStandsNow()
    {
        var offer = Offer();
        var (client, hidden) = NextClient(offer, on: true);

        await client.HideAsync(_actor, Guid.NewGuid(), CancellationToken.None);
        await hidden.DidNotReceiveWithAnyArgs().HideAsync(default, default, default, default, default);

        await client.HideAsync(_actor, offer.AfterSlotId, CancellationToken.None);
        await hidden.Received(1).HideAsync(_actor, HiddenBannerKind.NextClass, offer.AfterSlotId, null, Arg.Any<CancellationToken>());
    }
}
