using Bunit;
using Xunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// Bug #10301 — the row «повернення коштів» of «Потребує дії» names a payment only by id; its sheet loads the payment and shows the payments cell's refund sheet.
public sealed class RefundOwedSheetTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly DateTimeOffset Moment = new(2026, 11, 13, 9, 0, 0, TimeSpan.Zero);

    private static PaymentDto Payment(string status) => new(
        Guid.NewGuid(), $"booking-{Guid.NewGuid():N}", Guid.Empty, 50000,
        "Yin", status, Moment,
        null, null, null, "Ірина Мороз", null, null, null, "booking.cancelled", Moment, "Charge");

    private IRenderedComponent<RefundOwedSheet> RenderSheet(IHostPaymentClient client, Guid paymentId, Action? onSettled = null)
    {
        Services.AddScoped(_ => client);
        return Render<RefundOwedSheet>(p => p
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.PaymentId, paymentId)
            .Add(c => c.OnSettled, () => onSettled?.Invoke())
            .Add(c => c.OnClose, () => { }));
    }

    [Fact]
    public void APaymentOwingARefund_ShowsTheRefundSheet()
    {
        var payment = Payment("RefundOwed");
        var client = Substitute.For<IHostPaymentClient>();
        client.GetStatusAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>()).Returns(payment);

        var cut = RenderSheet(client, payment.Id);

        Assert.Contains("500", cut.Find(".rs-amount").TextContent);
        Assert.Single(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!); // the refund key of the sheet's own dock (#10944)
    }

    // #10937 layer 7 (boards RefundUnconfirmed, DeskRefundUnconfirmed) — the same row, once its attempt is flagged, opens the host's choice instead of the refund key.
    [Fact]
    public void APaymentWhoseRefundAttemptIsUnconfirmed_ShowsTheHostsChoice_NotTheRefundSheet()
    {
        var payment = Payment("RefundOwed");
        var attempt = Payment("Pending") with { Id = Guid.NewGuid(), Kind = "Refund" };
        var client = Substitute.For<IHostPaymentClient>();
        client.GetStatusAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>()).Returns(payment);
        client.GetUnconfirmedRefundAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>()).Returns(attempt);

        var cut = RenderSheet(client, payment.Id);

        Assert.Empty(cut.FindAll(".rs-body"));
        Assert.Single(cut.FindAll(".urs-body"));
        Assert.Equal(2, Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!.Count);
    }

    [Theory]
    [InlineData("Refunded")]
    [InlineData("Completed")]
    public void APaymentThatNoLongerOwesARefund_DrawsNoSheet_AndTheRowIsTakenOff(string status)
    {
        var settled = false;
        var payment = Payment(status);
        var client = Substitute.For<IHostPaymentClient>();
        client.GetStatusAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>()).Returns(payment);

        var cut = RenderSheet(client, payment.Id, () => settled = true);

        Assert.Empty(cut.FindAll(".rs-body"));
        Assert.True(settled);
    }

    [Fact]
    public void AMissingPayment_DrawsNoSheet_AndTheRowIsTakenOff()
    {
        var settled = false;
        var client = Substitute.For<IHostPaymentClient>();
        client.GetStatusAsync(TenantGuid, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PaymentDto?)null);

        var cut = RenderSheet(client, Guid.NewGuid(), () => settled = true);

        Assert.Empty(cut.FindAll(".rs-body"));
        Assert.True(settled);
    }
}
