// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #13825 — the one mapping from the event detail to what the person is told of their own booking.
public sealed class BookedClassFactsTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 13, 16, 0, 0, TimeSpan.Zero);

    private static readonly EventDetailViewModel Model = new(
        Guid.NewGuid(), "Vinyasa flow", Start, Start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія Бондар", Guid.NewGuid(), 10, 4, "Published", "Зала 1", 30000, null)
    {
        CancellationWindow = TimeSpan.FromHours(12),
        StreetAddress = "вул. Сагайдачного, 12",
        AddressLocality = "Київ",
        AddressNote = "2 поверх",
        AutoCancelMin = 3,
        AutoCancelCheckUtc = Start.AddHours(-5),
    };

    private static BookedClassDto Map(
        EventDetailViewModel? model = null, BookingPaymentState? payment = null, bool attendsOnline = false, bool countVisible = true, bool autoCancel = true, (bool, bool) trial = default,
        BookedMembershipView? membership = null) =>
        BookedClassFacts.From(model ?? Model, Guid.NewGuid(), payment, attendsOnline, movedLate: false, trial, countVisible, membership, leader: null, autoCancel);

    [Fact]
    public void TheFreeWindow_IsTheStartLessTheOwnersOwn() => Assert.Equal(Start.AddHours(-12), Map().FreeCancelUntilUtc);

    [Fact]
    public void TheAddressToRead_CarriesTheNote_AndTheOneToRouteDoesNot()
    {
        var booked = Map();

        Assert.Contains("2 поверх", booked.Address);
        Assert.DoesNotContain("2 поверх", booked.RoutableAddress);
    }

    [Fact]
    public void AHybridClassAttendedOnline_HasNoAddress_AndTheSameClassInTheHallHas()
    {
        var hybrid = Model with { Format = "Hybrid" };

        var online = Map(hybrid, attendsOnline: true);
        Assert.True(online.IsOnline);
        Assert.Null(online.Address);
        Assert.Null(online.RoutableAddress);
        Assert.NotNull(Map(hybrid).Address);
    }

    [Fact]
    public void TheCountOfOthers_IsNullWhenTheClassHidesIt()
    {
        Assert.Equal(4, Map().Booked);
        Assert.Null(Map(countVisible: false).Booked);
    }

    // #14109 — whether a child still has a seat: of a hybrid class the hall's count decides, of an individual one every booking (#14124), and a hidden count does not open it.
    [Theory]
    [InlineData("InPerson", "Class", 10, 10, 0, true)]
    [InlineData("InPerson", "Class", 10, 9, 0, false)]
    [InlineData("Hybrid", "Class", 10, 12, 10, true)]
    [InlineData("Hybrid", "Class", 10, 12, 9, false)]
    [InlineData("Hybrid", "Individual", 1, 1, 0, true)]
    public void NoSeatLeft_IsReadFromTheSeatsAnotherPersonWouldTake(string format, string eventType, int capacity, int booked, int hallBooked, bool noSeatLeft)
    {
        var model = Model with { Format = format, EventType = eventType, Capacity = capacity, Booked = booked, HallBooked = hallBooked };

        Assert.Equal(noSeatLeft, Map(model, countVisible: false).NoSeatLeft);
    }

    [Theory]
    [InlineData(BookingPayFlow.StudioOnly, true, true, 35000L, true)]
    [InlineData(BookingPayFlow.StudioOnly, true, false, null, false)]
    [InlineData(BookingPayFlow.OnlineRequired, true, true, 35000L, false)]
    [InlineData(BookingPayFlow.OnlineRequired, true, false, null, false)]
    public void WhatIsOwed_IsTheOrdersOwnSum_AndSaysWhereItIsPaid(BookingPayFlow flow, bool canPay, bool debt, long? due, bool onSite)
    {
        var payment = Map(payment: new BookingPaymentState(flow, 30000, canPay, debt, BookingPaymentMark.AwaitingPayment, 35000)).Payment!;

        Assert.Equal(due, payment.DueKopecks);
        Assert.Equal(onSite, payment.OnSiteOnly);
    }

    [Fact]
    public void TheCancellationForTooFew_IsSaidOnlyForAPaidClass_WithTheRuleOn()
    {
        Assert.Equal(3, Map().AutoCancelMin);
        Assert.Null(Map(autoCancel: false).AutoCancelMin);
        Assert.Null(Map(Model with { PriceKopecks = 0 }).AutoCancelMin);
        Assert.Null(Map(Model with { Status = "Cancelled" }).AutoCancelCheckUtc);
    }

    [Fact]
    public void AFreeClass_IsNoTrial()
    {
        Assert.True(Map(trial: (true, false)).IsTrial);
        Assert.False(Map(Model with { PriceKopecks = 0 }, trial: (true, false)).IsTrial);
    }
}
