// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Bug #9021 (boards ActualHostUnpaid / ActualHostUnpaidSheet, D52-R16): the sheet of the host's row of an unpaid booking — who has not paid, the class, how much and until when; the dock
// «Clear · Remind · Accept» (no «Back»: a sheet closes by swipe or scrim, D52-E2; #9210). (The test context runs the default resource, so the words assert the English values.)
public sealed class UnpaidBookingSheetTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid Booking = Guid.NewGuid();

    private readonly IHostPaymentClient _payments = Substitute.For<IHostPaymentClient>();
    private readonly IActionItemsClient _items = Substitute.For<IActionItemsClient>();
    private ActionItemRow _row = Row();
    private int _dismissed;
    private int _closed;
    private int _accepted;

    private static ActionItemRow Row() =>
        new(new ActionItemDto(Guid.NewGuid(), ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Booking, Now.AddHours(2), Now.AddHours(-1), Now.AddHours(3),
                ActionItemStatus.Open, null, true, Studio),
            "Хатха для початківців", Guid.NewGuid(), PayerName: "Ірина Ш.", OwedKopecks: 30000);

    private IRenderedComponent<UnpaidBookingSheet> RenderSheet()
    {
        Services.AddScoped(_ => _payments);
        Services.AddScoped(_ => _items);
        return Render<UnpaidBookingSheet>(p => p
            .Add(x => x.Row, _row)
            .Add(x => x.Actor, Actor)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(x => x.OnAcceptPayment, EventCallback.Factory.Create(this, () => _accepted++))
            .Add(x => x.OnDismissed, EventCallback.Factory.Create(this, () => _dismissed++)));
    }

    // #13521 (board ActualHostUnpaidSheetLater): a pay-by on another day names the day, as the feed row does; today it stays the bare time.
    [Theory]
    [InlineData(1, "15:00")]
    [InlineData(27, "пт 17:00")]
    public void PayBy_NamesTheDay_OnlyWhenItIsNotToday(int hoursAhead, string expected)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("uk-UA");
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FixedClock(Now)));
        _row = _row with { Item = _row.Item with { DeadlineUtc = Now.AddHours(hoursAhead) } };

        var cut = RenderSheet();

        System.Globalization.CultureInfo.CurrentCulture = culture;
        Assert.Equal(expected, cut.FindAll(".ubs-row")[3].QuerySelector("dd")!.TextContent);
    }

    private string[] DockLabels() => [.. Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label)];

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void ItSaysWhoHasNotPaid_ForWhichClass_HowMuch_AndTheDockIsClearRemindTakePayment()
    {
        var cut = RenderSheet();

        Assert.Contains("Ірина Ш.", cut.Find(".ubs-who").TextContent);
        Assert.Contains("Хатха для початківців", cut.Markup);
        Assert.Contains("300 ₴", cut.Markup);
        Assert.Equal(["Clear", "Remind", "Accept"], DockLabels());
    }

    // #11783 (board ActualHostUnpaidSheetPartly): a seat that has paid part of its price says so, and the sum reads «what is left of the whole».
    [Fact]
    public void APartlyPaidBooking_SaysItPaidPart_AndWhatIsLeftOfTheWhole()
    {
        _row = _row with { OwedKopecks = 20000, OrderAmountKopecks = 30000 };

        var cut = RenderSheet();

        Assert.Contains("paid part of the booking", cut.Find(".ubs-sub").TextContent);
        Assert.Contains("200 ₴ left of 300 ₴", cut.Markup);
        Assert.DoesNotContain("not paid", cut.Find(".ubs-sub").TextContent);
    }

    // #12087 (D52-X61, boards ActualHostUnpaidSheetPartly / DeskActualHostUnpaidSheetPartly): a part-paid seat gets «Write off» before the primary key.
    [Fact]
    // The unpaid case is the first test of this class: its dock is «Clear · Remind · Accept», with no write-off.
    public void APartlyPaidBooking_OffersWriteOff_BeforeTakePayment()
    {
        _row = _row with { OwedKopecks = 20000, OrderAmountKopecks = 30000 };
        RenderSheet();

        Assert.Equal(["Clear", "Remind", "Write off", "Accept"], DockLabels());
        var key = DockKeyOf("Write off");
        Assert.Equal(("hryvnia-off", DockKeyKind.Default), (key.IconName, key.Kind));
    }

    // Board DebtWriteOff: the key opens the step; only the step's own key writes off what is left, through the booking's order, and the page drops the row.
    [Fact]
    public async Task WriteOff_OpensTheStep_AndWritesOffOnlyAfterItsKey_ThroughTheBookingsOrder()
    {
        _row = _row with { OwedKopecks = 20000, OrderAmountKopecks = 30000 };
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Write off").OnClick.InvokeAsync);

        Assert.Contains("Write off the rest?", cut.Find(".fcs-question").TextContent);
        Assert.Contains("200 ₴ more of 300 ₴ · Хатха для початківців", cut.Find(".fcs-facts").TextContent);
        Assert.Contains("100 ₴ already paid", cut.Find(".fcs-consequences").TextContent);
        await _payments.DidNotReceiveWithAnyArgs().WriteOffRemainderOfSubjectAsync(default, default!, default);

        var confirm = DockKeyOf("Write off 200 ₴");
        Assert.Equal(DockKeyKind.Danger, confirm.Kind);
        await cut.InvokeAsync(confirm.OnClick.InvokeAsync);

        await _payments.Received(1).WriteOffRemainderOfSubjectAsync(Studio, $"booking-{Booking}", Arg.Any<CancellationToken>());
        Assert.Equal(1, _dismissed);
        Assert.Equal(0, _accepted);
    }

    [Fact]
    public async Task WriteOff_WhenACheckoutIsStillOpen_TheStepSaysWhy_AndTheRowStays()
    {
        _row = _row with { OwedKopecks = 20000, OrderAmountKopecks = 30000 };
        _payments.WriteOffRemainderOfSubjectAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("payment.checkout_still_open"));
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Write off").OnClick.InvokeAsync);
        await cut.InvokeAsync(DockKeyOf("Write off 200 ₴").OnClick.InvokeAsync);

        Assert.Equal(0, _dismissed);
        Assert.NotEmpty(cut.FindAll(".fcs .flow-inline-message-error"));
        Assert.DoesNotContain("payment.checkout_still_open", cut.Markup, StringComparison.Ordinal);
    }

    // A failure that is not the domain's (the database, the connection) must not take the circuit down: the step says so, the row stays, and its key is pressable again.
    [Fact]
    public async Task WriteOff_WhenTheStoreFails_TheStepSaysSomethingWentWrong_AndCanBePressedAgain()
    {
        _row = _row with { OwedKopecks = 20000, OrderAmountKopecks = 30000 };
        _payments.WriteOffRemainderOfSubjectAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new TimeoutException("db"));
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Write off").OnClick.InvokeAsync);
        await cut.InvokeAsync(DockKeyOf("Write off 200 ₴").OnClick.InvokeAsync);

        Assert.Equal(0, _dismissed);
        Assert.Contains("An unexpected error occurred", cut.Find(".fcs").TextContent);
        Assert.True(DockKeyOf("Write off 200 ₴").Enabled);
    }

    [Fact]
    public async Task Remind_AsksThePayerOnceThroughTheBookingsOrder_AndAnswersInPlace()
    {
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Remind").OnClick.InvokeAsync);

        await _payments.Received(1).RemindAsync(Studio, $"booking-{Booking}", Actor, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Contains("Reminder sent", cut.Find(".ubs-notice").TextContent));
    }

    [Fact]
    public async Task Remind_WhenTheStoreFails_SaysSomethingWentWrong_AndTheDockComesBack()
    {
        _payments.RemindAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new TimeoutException("db"));
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Remind").OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Contains("An unexpected error occurred", cut.Find(".ubs-notice").TextContent));
        Assert.True(DockKeyOf("Remind").Enabled);
    }

    [Fact]
    public async Task TakePayment_HandsOverToTheClassSheet_WithoutClearingOrRemindingAnything()
    {
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Accept").OnClick.InvokeAsync);
        Assert.Equal(1, _accepted);

        Assert.Equal(0, _closed);
        Assert.Equal(0, _dismissed);
        await _items.DidNotReceive().DismissAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _payments.DidNotReceive().RemindAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Clear_DismissesTheItemWithoutAPayment_AndTellsThePage()
    {
        _items.DismissAsync(Actor.Value, _row.Item.Id, Arg.Any<CancellationToken>()).Returns(true);
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Clear").OnClick.InvokeAsync);

        await _items.Received(1).DismissAsync(Actor.Value, _row.Item.Id, Arg.Any<CancellationToken>());
        Assert.Equal(1, _dismissed);
        Assert.Equal(0, _accepted);
        await _payments.DidNotReceive().RemindAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Clear_WhenTheItemWasNotClosed_LeavesThePageAlone()
    {
        _items.DismissAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Clear").OnClick.InvokeAsync);

        Assert.Equal(0, _dismissed);
    }
}
