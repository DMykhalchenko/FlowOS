// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Pages.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6424 — the T2P deeplink handoff's fallback landing (canon: docs/ui/pages/payments/mono-terminal/return/spec.md).
// CheckAsync is the internal, directly-invokable tick (InternalsVisibleTo), the same shape PaymentDetail's own
// #6441 CheckLiveStatusAsync and EventDetail's/RecordPaymentSheet's #6424 CheckTerminalChargeStatusAsync use.
public sealed class TerminalChargeReturnPageTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    [Fact]
    public void NoTenantClaim_RendersNotFound()
    {
        var cut = RenderPage(Guid.NewGuid(), new FakePaymentClient(), tenantId: null);

        cut.WaitForAssertion(() => Assert.Contains("not found", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SettledAlready_RendersSettled_WithoutEverShowingChecking()
    {
        var paymentId = Guid.NewGuid();
        var client = new FakePaymentClient();
        client.StatusSequence.Enqueue("Completed");

        var cut = RenderPage(paymentId, client, TenantGuid);

        cut.WaitForAssertion(() => Assert.Contains("confirmed", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.Contains($"item={paymentId:D}", cut.Find(".tcr-action").GetAttribute("href"));
    }

    [Fact]
    public void DeclinedAlready_RendersDeclined()
    {
        var paymentId = Guid.NewGuid();
        var client = new FakePaymentClient();
        client.StatusSequence.Enqueue("Failed");

        var cut = RenderPage(paymentId, client, TenantGuid);

        cut.WaitForAssertion(() => Assert.Contains("not confirmed", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task StillPending_KeepsChecking_UntilATickResolvesIt()
    {
        var paymentId = Guid.NewGuid();
        var client = new FakePaymentClient();
        client.StatusSequence.Enqueue("Pending"); // the inline first check, on OnInitializedAsync

        var cut = RenderPage(paymentId, client, TenantGuid);
        cut.WaitForAssertion(() => Assert.Contains("Checking", cut.Markup, StringComparison.OrdinalIgnoreCase));

        client.StatusSequence.Enqueue("Completed");
        var page = cut.FindComponent<TerminalChargeReturnPage>();
        var stop = await cut.InvokeAsync(() => page.Instance.CheckAsync(TenantGuid, CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Contains("confirmed", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PaymentNotFoundForThisTenant_RendersNotFound()
    {
        var paymentId = Guid.NewGuid();
        var client = new FakePaymentClient(); // empty StatusSequence -> null, same as "no such payment"

        var cut = RenderPage(paymentId, client, TenantGuid);

        cut.WaitForAssertion(() => Assert.Contains("not found", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("/me/feed?group=payments", cut.Find(".tcr-action").GetAttribute("href"));
        Assert.DoesNotContain("item=", cut.Find(".tcr-action").GetAttribute("href"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid paymentId, IHostPaymentClient client, Guid? tenantId)
    {
        Services.AddScoped(_ => client);

        List<Claim> claims = [];
        if (tenantId is { } tenant)
            claims.Add(new Claim("tenant_id", tenant.ToString()));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TerminalChargeReturnPage>(child => child.Add(p => p.PaymentId, paymentId)));
    }

    // Every member but the one this page calls throws — the page must not reach for anything else.
    private sealed class FakePaymentClient : IHostPaymentClient
    {
        public Queue<string?> StatusSequence { get; } = new();

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult(StatusSequence.Count > 0 ? StatusSequence.Dequeue() : null);

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, PlatformActorId viewer, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId, string providerTransactionReference, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemindAsync(Guid tenantId, string subjectRef, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId requestedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostSettleRefundResult> SettleRefundAsync(Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RecordRefundAsync(Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
