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
// «Back · Remind · Take payment». (The test context runs the default resource, so the words assert the English values.)
public sealed class UnpaidBookingSheetTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid Booking = Guid.NewGuid();

    private readonly IHostPaymentClient _payments = Substitute.For<IHostPaymentClient>();
    private int _closed;
    private int _accepted;

    private static ActionItemRow Row() =>
        new(new ActionItemDto(Guid.NewGuid(), ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Booking, Now.AddHours(2), Now.AddHours(-1), Now.AddHours(3),
                ActionItemStatus.Open, null, true, Studio),
            "Хатха для початківців", Guid.NewGuid(), PayerName: "Ірина Ш.", OwedKopecks: 30000);

    private IRenderedComponent<UnpaidBookingSheet> RenderSheet()
    {
        Services.AddScoped(_ => _payments);
        return Render<UnpaidBookingSheet>(p => p
            .Add(x => x.Row, Row())
            .Add(x => x.Actor, Actor)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(x => x.OnAcceptPayment, EventCallback.Factory.Create(this, () => _accepted++)));
    }

    private string[] DockLabels() => [.. Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label)];

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void ItSaysWhoHasNotPaid_ForWhichClass_HowMuch_AndTheDockIsBackRemindTakePayment()
    {
        var cut = RenderSheet();

        Assert.Contains("Ірина Ш.", cut.Find(".ubs-who").TextContent);
        Assert.Contains("Хатха для початківців", cut.Markup);
        Assert.Contains("300 ₴", cut.Markup);
        Assert.Equal(["Back", "Remind", "Take payment"], DockLabels());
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
    public async Task TakePayment_HandsOverToTheClassSheet_AndBackClosesWithoutDoingAnything()
    {
        var cut = RenderSheet();

        await cut.InvokeAsync(DockKeyOf("Take payment").OnClick.InvokeAsync);
        Assert.Equal(1, _accepted);

        await cut.InvokeAsync(DockKeyOf("Back").OnClick.InvokeAsync);
        Assert.Equal(1, _closed);
        await _payments.DidNotReceive().RemindAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }
}
