// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13825 (boards EventStudentBooked, EventStudentUnpaid, EventStudentBookedOnSite, EventStudentBookedMembership, BookedCancel, BookedCancelPlan, BookedCancelUnpaid) — the app's sheet of a booked class and
// its cancellation, and the mapping both the web's sheet and the first-party API read.
public sealed class BookedClassTests : FlowOSTestContext
{
    // 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IBookedClassClient _client = Substitute.For<IBookedClassClient>();
    private readonly IEventDetailClient _events = Substitute.For<IEventDetailClient>();
    private readonly Guid _actor = Guid.NewGuid();
    private readonly Guid _slot = Guid.NewGuid();
    private readonly Guid _booking = Guid.NewGuid();
    private int _cancelled;

    public BookedClassTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_client);
        Services.AddSingleton(Substitute.For<IDeviceCalendar>());
        Services.AddSingleton(_events);
    }

    // Tomorrow 18:00 in Kyiv; the free window closes twelve hours before, today it is open.
    private BookedClassDto Booked(BookingPaymentFacts? payment = null) => new(
        _booking, _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), SpaceName: "Простір Дихання", HallName: "Зала 1",
        Address: "вул. Сагайдачного, 12, Київ · 2 поверх", RoutableAddress: "вул. Сагайдачного, 12, Київ", WhatToBring: "Килимок", TeacherName: "Марія Бондар",
        Capacity: 10, Booked: 4, Payment: payment);

    private void Answer(BookedClassDto? booked) => _client.GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns(booked);

    private IRenderedComponent<BookedClass> Draw(Func<Exception, bool>? onFailure = null) => Render<BookedClass>(p => p
        .Add(x => x.ActorId, _actor).Add(x => x.SlotId, _slot).Add(x => x.OnFailure, onFailure)
        .Add(x => x.OnCancelled, EventCallback.Factory.Create(this, () => _cancelled++)));

    private DockKey Key() => Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName != "wallet");   // «Save as» stands beside the key of the booking

    private Task Press(IRenderedComponent<BookedClass> cut) => cut.InvokeAsync(() => Key().OnClick.InvokeAsync());

    [Fact]
    public void ABookedClass_SaysWhereWithWhatAndWho_AndOffersToCancel()
    {
        Answer(Booked(new BookingPaymentFacts(BookingPaymentMark.Paid)));

        var cut = Draw();

        var text = cut.Markup;
        foreach (var said in new[] { "Vinyasa flow", "Простір Дихання", "Сагайдачного", "Килимок", "Марія Бондар" })
            Assert.Contains(said, text);
        Assert.DoesNotContain("/me/messages", text);
        Assert.Equal(DockKeyKind.Destructive, Key().Kind);
        Assert.Equal(DockRoles.ConfirmOpener, Key().Role);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoneyOwed_IsSaidOnlineOrAtThePlace_NeverBoth(bool onSite)
    {
        Answer(Booked(new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, onSite ? null : Now.AddHours(4), onSite)));

        var text = Draw().Markup;

        Assert.Contains("350", text);
        Assert.Equal(!onSite, text.Contains("16:00", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheCancelKey_AsksFirst_AndTheStepSaysWhatBecomesOfTheMoney()
    {
        Answer(Booked(new BookingPaymentFacts(BookingPaymentMark.Membership)));
        var cut = Draw();

        await Press(cut);

        await _events.DidNotReceiveWithAnyArgs().CancelAsync(default, default, default!, default);
        var step = cut.Find("[data-confirm-step]").TextContent;
        Assert.Contains("Vinyasa flow", step);
        Assert.Contains("Простір Дихання", step);
        Assert.Contains("06:00", step);
        Assert.Equal(DockRoles.Confirm, Key().Role);
    }

    [Fact]
    public async Task AConfirmedCancellation_CancelsThisBooking_AndTellsTheHost()
    {
        Answer(Booked());
        _events.CancelAsync(_slot, _booking, "student_cancelled", Arg.Any<CancellationToken>()).Returns(CancelOutcome.Cancelled);
        var cut = Draw();

        await Press(cut);
        await Press(cut);

        Assert.Equal(1, _cancelled);
        await _events.Received(1).CancelAsync(_slot, _booking, "student_cancelled", Arg.Any<CancellationToken>());
    }

    // In the app the device's culture and the app's language differ: every date is read in the language.
    [Fact]
    public async Task OnAPhoneInEnglish_TheDatesFollowTheLanguageOfTheApp()
    {
        var (device, language) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            Answer(Booked() with { StartUtc = Now.AddDays(3), EndUtc = Now.AddDays(3).AddHours(1), FreeCancelUntilUtc = Now.AddDays(2) });
            var cut = Draw();
            Assert.Contains("січ", cut.Markup);
            Assert.DoesNotContain("Jan", cut.Markup);

            await Press(cut);

            Assert.Contains("січ", cut.Find("[data-confirm-step]").TextContent);
            Assert.DoesNotContain("Jan", cut.Markup);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (device, language);
        }
    }

    [Theory]
    [InlineData(CancelOutcome.ClassStarted)]
    [InlineData(CancelOutcome.Failed)]
    public async Task ARefusedCancellation_IsSaidInTheStep_AndTheStepStays(CancelOutcome outcome)
    {
        Answer(Booked());
        _events.CancelAsync(default, default, default!, default).ReturnsForAnyArgs(outcome);
        var cut = Draw();

        await Press(cut);
        await Press(cut);

        Assert.Equal(0, _cancelled);
        Assert.NotEqual(string.Empty, cut.Find("[data-confirm-step] [role=alert]").TextContent.Trim());
    }

    [Fact]
    public async Task ABrokenCancellation_IsSaidToo()
    {
        Answer(Booked());
        _events.CancelAsync(default, default, default!, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        var cut = Draw();

        await Press(cut);
        await Press(cut);

        Assert.Equal(0, _cancelled);
        cut.Find("[data-confirm-step] [role=alert]");
    }

    [Fact]
    public async Task LeavingTheStep_BringsTheBookingAndItsKeyBack()
    {
        Answer(Booked());
        var cut = Draw();
        await Press(cut);

        await cut.InvokeAsync(() => cut.FindComponent<FlowConfirmStep>().Instance.EscapePressed());

        Assert.Empty(cut.FindAll("[data-confirm-step]"));
        Assert.Contains("Килимок", cut.Markup);
        Assert.Equal(DockRoles.ConfirmOpener, Key().Role);
    }

    [Fact]
    public void AClassThePersonHoldsNoBookingFor_IsNotFound_WithNoKey()
    {
        Answer(null);

        var cut = Draw();

        cut.Find("[data-testid=booked-none]");
        Assert.Null(Services.GetRequiredService<ShellDockState>().Current);
    }

    [Fact]
    public void AStartedClass_CannotBeCancelled()
    {
        Answer(Booked() with { StartUtc = Now.AddMinutes(-10), EndUtc = Now.AddMinutes(50), FreeCancelUntilUtc = Now.AddHours(-12) });

        var cut = Draw();

        Assert.Contains("12:50", cut.Markup);
        Assert.Null(Services.GetRequiredService<ShellDockState>().Current);
    }

    [Fact]
    public void AFailedRead_OffersARetry_AndTheRetryShowsTheClass()
    {
        _client.GetAsync(default, default, default).ReturnsForAnyArgs(_ => throw new HttpRequestException("no network"), _ => Booked());
        var cut = Draw();

        Assert.Contains("Failed to load the event.", cut.Find("[role=alert]").TextContent);   // #14028
        cut.Find(".fer-retry").Click();

        Assert.Contains("Vinyasa flow", cut.Markup);
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Fact]
    public void AFailureTheHostAnswers_DrawsNoError()
    {
        _client.GetAsync(default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("signed out"));

        Assert.Empty(Draw(_ => true).FindAll(".fer"));
    }

    [Fact]
    public async Task ClosingTheSheet_TakesItsKeyAway()
    {
        Answer(Booked());
        Draw();
        Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current);

        await DisposeComponentsAsync();

        Assert.Null(Services.GetRequiredService<ShellDockState>().Current);
    }

    // #13836 — the same sheet for a class not booked yet, and the booking made in it.
    [Fact]
    public async Task WithoutABooking_TheHostsContentStands_UntilTheBookingIsMade()
    {
        Answer(null);
        var cut = Render<BookedClass>(p => p.Add(x => x.ActorId, _actor).Add(x => x.SlotId, _slot).Add(x => x.NotBooked, "<i id='to-book'></i>"));
        cut.Find("#to-book");
        Assert.Empty(cut.FindAll("[data-testid=class-none]"));

        Answer(Booked());
        await cut.Instance.ReloadAsync();

        Assert.Empty(cut.FindAll("#to-book"));
        Assert.Contains("Vinyasa flow", cut.Markup);
        Assert.Equal(DockKeyKind.Destructive, Key().Kind);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task AnUnpaidBooking_HasThePayKey_OnlyWhenItIsPaidOnline(bool onSite, int keys)
    {
        Answer(Booked(new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, onSite ? null : Now.AddHours(4), onSite)));
        var paid = new List<string>();
        var cut = Render<BookedClass>(p => p.Add(x => x.ActorId, _actor).Add(x => x.SlotId, _slot).Add(x => x.OnPay, paid.Add));

        var dock = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Equal(keys, dock.Count);
        if (onSite)
            return;

        Assert.Equal((DockKeyKind.Destructive, DockKeyKind.Primary), (dock[0].Kind, dock[1].Kind));
        await cut.InvokeAsync(() => dock[1].OnClick.InvokeAsync());
        Assert.Equal([$"/me/feed?event={_slot}&pay={Booked().BookingId}"], paid);
    }

    // The order of a new booking comes a moment after the seat.
    [Fact]
    public async Task ANewBookingThatIsOwedFor_IsReadUntilItSaysSo()
    {
        BookedClass.OrderPollInterval = TimeSpan.FromMilliseconds(5);
        Services.AddSingleton(TimeProvider.System);
        Answer(null);
        var cut = Render<BookedClass>(p => p.Add(x => x.ActorId, _actor).Add(x => x.SlotId, _slot).Add(x => x.OnPay, (string _) => { }));
        _client.GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns(
            Booked(), Booked(), Booked(new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, DateTimeOffset.MaxValue.AddDays(-2))));

        await cut.Instance.ReloadAsync(awaitDebt: true);

        Assert.Contains("350", cut.Markup);
        await _client.Received(4).GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>());
    }
}
