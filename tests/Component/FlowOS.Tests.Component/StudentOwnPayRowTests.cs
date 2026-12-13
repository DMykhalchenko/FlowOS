// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class StudentOwnPayRowTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 7, 9, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto Item(bool onSiteOnly = false, long? due = 30000, BookingPaymentMark mark = BookingPaymentMark.AwaitingPayment, DateTimeOffset? end = null, bool booked = true) =>
        new(Guid.NewGuid(), "Йога", Now.AddHours(2), end ?? Now.AddHours(3), "Space", "Марія",
            BookingId: booked ? Guid.NewGuid() : null, PaymentMark: mark, DueKopecks: due, OnSiteOnly: onSiteOnly);

    [Fact]
    public void AnUnpaidBookingThatCanBePaidOnScreen_IsAnActionRow() =>
        Assert.True(StudentOwnPayRow.IsOwed(Item(), Now));

    [Fact]
    public void AnUnpaidBookingPaidAtThePlace_IsNotAnActionRow() =>
        Assert.False(StudentOwnPayRow.IsOwed(Item(onSiteOnly: true), Now));

    [Fact]
    public void AnythingElse_IsNotAnActionRow()
    {
        Assert.False(StudentOwnPayRow.IsOwed(Item(mark: BookingPaymentMark.Paid), Now));
        Assert.False(StudentOwnPayRow.IsOwed(Item(due: 0), Now));
        Assert.False(StudentOwnPayRow.IsOwed(Item(end: Now.AddMinutes(-1)), Now));
        Assert.False(StudentOwnPayRow.IsOwed(Item(booked: false), Now));
    }
}
