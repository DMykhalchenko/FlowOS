// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Payments;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6424, #11731 — the page the terminal hands the phone back to (boards TerminalReturn*; canon: docs/ui/pages/payments/mono-terminal/return/spec.md).
// TickAsync is the internal, directly-invokable poll tick (InternalsVisibleTo), the shape PaymentDetail's own live check uses.
public sealed class TerminalChargeReturnPageTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly Guid ActorGuid = Guid.NewGuid();
    private readonly SettableClock _clock = new();

    private sealed class SettableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2099, 1, 7, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    // status, refund — the title, the line under it.
    [Theory]
    [InlineData("Pending", false, "Checking the payment", "Waiting for the bank")]
    [InlineData("Completed", false, "Payment confirmed", "The bank confirmed the payment.")]
    [InlineData("Accepted", false, "Payment confirmed", "The bank confirmed the payment.")]
    [InlineData("RefundOwed", false, "Payment confirmed", "The bank confirmed the payment.")]
    [InlineData("Refunded", false, "Payment confirmed", "The bank confirmed the payment.")]
    [InlineData("Failed", false, "Payment not confirmed", "The bank did not confirm the payment.")]
    [InlineData("Expired", false, "Payment not confirmed", "The bank did not confirm the payment.")]
    [InlineData("Pending", true, "Checking the refund", "Waiting for the bank")]
    [InlineData("Completed", true, "Money returned", "The bank confirmed the refund.")]
    [InlineData("RefundFailed", true, "Refund not confirmed", "The bank did not confirm the refund.")]
    [InlineData("Failed", true, "Refund not confirmed", "The bank did not confirm the refund.")]
    public void EachStateOfAChargeAndARefund_SaysItsOwnTitleAndLine(string status, bool refund, string title, string line)
    {
        var cut = RenderPage(Guid.NewGuid(), new FakeReturnClient(new TerminalReturnView(status, refund, ReadAsPayee: false)));

        cut.WaitForAssertion(() => Assert.Equal(title, cut.Find(".tcr-title").TextContent.Trim()));
        Assert.Contains(line, cut.Find(".tcr-line").TextContent, StringComparison.Ordinal);
        // A check in flight offers no key: there is nothing to act on yet.
        Assert.Equal(status == "Pending" ? 0 : 1, cut.FindAll(".tcr-action").Count);
    }

    [Fact]
    public void AHost_IsOfferedThePaymentItself()
    {
        var paymentId = Guid.NewGuid();

        var cut = RenderPage(paymentId, new FakeReturnClient(new TerminalReturnView("Completed", IsRefund: false, ReadAsPayee: false)));

        cut.WaitForAssertion(() => Assert.Equal($"/me/feed?group=payments&item={paymentId:D}", cut.Find(".tcr-action").GetAttribute("href")));
        Assert.Contains("Open payment", cut.Find(".tcr-action").TextContent, StringComparison.Ordinal);
    }

    // Owner 29.11: a teacher's «Оплати» cell is read-only and opens no payment, so their key names the list.
    [Fact]
    public void ATeacherPayee_IsOfferedTheirListOfPayments()
    {
        var cut = RenderPage(Guid.NewGuid(), new FakeReturnClient(new TerminalReturnView("Completed", IsRefund: false, ReadAsPayee: true)), hasStudio: false);

        cut.WaitForAssertion(() => Assert.Equal("/me/feed?group=payments", cut.Find(".tcr-action").GetAttribute("href")));
        Assert.Contains("To payments", cut.Find(".tcr-action").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void NoSuchPayment_SaysSo_AndLeadsToTheList()
    {
        var cut = RenderPage(Guid.NewGuid(), new FakeReturnClient((TerminalReturnView?)null));

        cut.WaitForAssertion(() => Assert.Equal("Payment not found", cut.Find(".tcr-title").TextContent.Trim()));
        Assert.Empty(cut.FindAll(".tcr-line"));
        Assert.Equal("/me/feed?group=payments", cut.Find(".tcr-action").GetAttribute("href"));
        Assert.Contains("To payments", cut.Find(".tcr-action").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void SomeoneWithNoActor_IsAnsweredAsNotFound_WithoutARead()
    {
        var client = new FakeReturnClient(new TerminalReturnView("Completed", IsRefund: false, ReadAsPayee: false));

        var cut = RenderPage(Guid.NewGuid(), client, hasActor: false);

        cut.WaitForAssertion(() => Assert.Equal("Payment not found", cut.Find(".tcr-title").TextContent.Trim()));
        Assert.Empty(client.Reads);
    }

    [Fact]
    public void TheRead_CarriesTheSignedInActorAndStudio()
    {
        var paymentId = Guid.NewGuid();
        var client = new FakeReturnClient(new TerminalReturnView("Completed", IsRefund: false, ReadAsPayee: false));

        var cut = RenderPage(paymentId, client);

        cut.WaitForAssertion(() => Assert.Equal((new TenantId(TenantGuid), paymentId, new PlatformActorId(ActorGuid)), Assert.Single(client.Reads)));
    }

    [Fact]
    public async Task APendingCharge_IsAskedAgain_UntilItSettles()
    {
        var client = new FakeReturnClient(new TerminalReturnView("Pending", IsRefund: false, ReadAsPayee: false), new TerminalReturnView("Completed", IsRefund: false, ReadAsPayee: false));
        var cut = RenderPage(Guid.NewGuid(), client);
        cut.WaitForAssertion(() => Assert.Equal("Checking the payment", cut.Find(".tcr-title").TextContent.Trim()));

        var page = cut.FindComponent<TerminalChargeReturnPage>();
        var stop = await cut.InvokeAsync(() => page.Instance.TickAsync(CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Equal("Payment confirmed", cut.Find(".tcr-title").TextContent.Trim()));
    }

    [Theory]
    [InlineData(false, "You can check the payment later.")]
    [InlineData(true, "You can check the refund later.")]
    public async Task AtTheCapOfThePoll_ThePageSaysItIsStillChecking_AndOffersTheKey(bool refund, string line)
    {
        var pending = new TerminalReturnView("Pending", refund, ReadAsPayee: false);
        var client = new FakeReturnClient(pending, pending);
        var cut = RenderPage(Guid.NewGuid(), client);
        cut.WaitForAssertion(() => Assert.NotEmpty(client.Reads));
        _clock.Now += TimeSpan.FromMinutes(10);

        var page = cut.FindComponent<TerminalChargeReturnPage>();
        var stop = await cut.InvokeAsync(() => page.Instance.TickAsync(CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Equal("Still checking", cut.Find(".tcr-title").TextContent.Trim()));
        Assert.Contains(line, cut.Find(".tcr-line").TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll(".tcr-action"));
        Assert.Single(client.Reads);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        Guid paymentId, ITerminalReturnClient client, bool hasStudio = true, bool hasActor = true)
    {
        Services.AddScoped(_ => client);
        Services.AddSingleton<TimeProvider>(_clock);

        List<Claim> claims = [];
        if (hasStudio)
            claims.Add(new Claim("tenant_id", TenantGuid.ToString()));
        if (hasActor)
            claims.Add(new Claim(FlowClaimTypes.PlatformActorId, ActorGuid.ToString()));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TerminalChargeReturnPage>(child => child.Add(p => p.PaymentId, paymentId)));
    }

    // Answers the queued views in turn, then «no such payment».
    private sealed class FakeReturnClient(params TerminalReturnView?[] views) : ITerminalReturnClient
    {
        private readonly Queue<TerminalReturnView?> _views = new(views);

        public List<(TenantId? Studio, Guid PaymentId, PlatformActorId Actor)> Reads { get; } = [];

        public Task<TerminalReturnView?> ReadAsync(TenantId? signedInStudio, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken)
        {
            Reads.Add((signedInStudio, paymentId, actor));
            return Task.FromResult(_views.Count > 0 ? _views.Dequeue() : null);
        }
    }
}
