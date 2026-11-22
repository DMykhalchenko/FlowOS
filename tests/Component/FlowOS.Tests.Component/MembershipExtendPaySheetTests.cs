// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// Boards MembershipPayQr / MembershipPayQrPaid (D52-M5): the QR of the link, then «Оплачено» by itself.
public sealed class MembershipExtendPaySheetTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private readonly IMembershipExtensionPaymentClient _payments = Substitute.For<IMembershipExtensionPaymentClient>();

    public MembershipExtendPaySheetTests() => Services.AddScoped(_ => _payments);

    private static MembershipExtended Extended() =>
        new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 13), 1600m, Guid.NewGuid(), "Тетяна Гнатюк", "8 занять");

    private static MembershipExtensionCheckout Monobank() =>
        new(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/inv-1"), QrCodeSvg.Encode("https://pay.example/inv-1"), null);

    private IRenderedComponent<MembershipExtendPaySheet> Render(TimeSpan? poll = null) =>
        Render<MembershipExtendPaySheet>(p => p
            .Add(c => c.Extended, Extended())
            .Add(c => c.TenantId, Tenant)
            .Add(c => c.PollInterval, poll ?? TimeSpan.FromMinutes(10)));

    [Fact]
    public void WaitingForTheBank_ShowsTheQr_TheAmount_AndWhoItIsFor()
    {
        _payments.StartAsync(default, default, default, default, default, default!, default, default!, default).ReturnsForAnyArgs(Monobank());

        var cut = Render();

        Assert.Contains("Тетяна Гнатюк", cut.Find(".mxp-name").TextContent);
        Assert.NotEmpty(cut.FindAll(".mxp-qr svg"));
        Assert.Contains("1", cut.Find(".mxp-amount").TextContent);
        Assert.Contains("600", cut.Find(".mxp-amount").TextContent);
        Assert.NotEmpty(cut.FindAll(".mxp-wait"));
        Assert.NotEmpty(cut.FindAll(".mxp-share"));
    }

    [Fact]
    public async Task WhenTheBankConfirms_TheSheetTurnsToPaid_AndTheDockGetsDone()
    {
        _payments.StartAsync(default, default, default, default, default, default!, default, default!, default).ReturnsForAnyArgs(Monobank());
        _payments.GetStateAsync(default, default, default).ReturnsForAnyArgs(MembershipExtensionPaymentState.Paid);

        var clock = new ManualTickClock();
        Services.AddSingleton<TimeProvider>(clock);

        var cut = Render(TimeSpan.FromSeconds(3));
        clock.Tick();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mxp-mark")), TimeSpan.FromSeconds(5));
        Assert.Empty(cut.FindAll(".mxp-qr"));
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Label == "Done");
        await Task.CompletedTask;
    }

    [Fact]
    public void ALinkThatCouldNotBeOpened_SaysSo_AndOffersANewOne()
    {
        _payments.StartAsync(default, default, default, default, default, default!, default, default!, default)
            .ReturnsForAnyArgs(new MembershipExtensionCheckout(null, null, "payment.no_online_rail"));

        var cut = Render();

        Assert.NotEmpty(cut.Find(".mxp-error").TextContent);
        Assert.NotEmpty(cut.FindAll(".mxp-share"));
        Assert.Empty(cut.FindAll(".mxp-qr"));
    }

    // The poll timer is fired by the test, so «the bank confirms» does not depend on how loaded the runner is (#11188).
    private sealed class ManualTickClock : TimeProvider
    {
        private Action? _fire;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _fire = () => callback(state);
            return new NoopTimer();
        }

        public void Tick() => (_fire ?? throw new InvalidOperationException("the sheet has not started its poll"))();

        private sealed class NoopTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
