// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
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

    // #12800 — what the feed's class row does with a booking paid at the place: no alert, no pay swipe, one quiet line. Stated here, where the feed reads it, so a change of the wiring is red.
    [Fact]
    public void ABookingPaidAtThePlace_HasNoPayAlertAndNoPaySwipe_ButTheQuietLine()
    {
        var item = Item(onSiteOnly: true);

        Assert.False(StudentOwnPayRow.AsksForPayment(item, Now));
        Assert.False(StudentOwnPayRow.OffersPaySwipe(item));
        Assert.True(StudentOwnPayRow.IsPaidAtThePlace(item, Now));
        Assert.Equal("Оплата на місці · 300 ₴", StudentOwnPayRow.OnSiteNote(item, Now, Localizer(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ABookingPayableOnScreen_KeepsItsAlertAndSwipe_AndHasNoQuietLine()
    {
        var item = Item();

        Assert.True(StudentOwnPayRow.AsksForPayment(item, Now));
        Assert.True(StudentOwnPayRow.OffersPaySwipe(item));
        Assert.False(StudentOwnPayRow.IsPaidAtThePlace(item, Now));
        Assert.Null(StudentOwnPayRow.OnSiteNote(item, Now, Localizer(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TheQuietLine_IsOnlyForABookingThatStillOwesAndHasNotEnded()
    {
        Assert.Null(StudentOwnPayRow.OnSiteNote(Item(onSiteOnly: true, mark: BookingPaymentMark.Paid), Now, Localizer(), CultureInfo.InvariantCulture));
        Assert.Null(StudentOwnPayRow.OnSiteNote(Item(onSiteOnly: true, due: 0), Now, Localizer(), CultureInfo.InvariantCulture));
        Assert.Null(StudentOwnPayRow.OnSiteNote(Item(onSiteOnly: true, end: Now.AddMinutes(-1)), Now, Localizer(), CultureInfo.InvariantCulture));
    }

    private static IStringLocalizer<PublicResource> Localizer() => new OneStringLocalizer();

    private sealed class OneStringLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, "Оплата на місці · {0} ₴");

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
