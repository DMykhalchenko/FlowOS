using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Feed;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #2326 — «Оплати»: pending payments awaiting acceptance, tenant-scoped.
public sealed class PaymentsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    [Fact]
    public async Task GetAsync_MapsPendingPayments_ToPaymentFeedItems()
    {
        var payment = View("Vinyasa drop-in", 15000, "Daria Koval");
        var client = new FakePaymentClient([payment]);
        var source = new PaymentsFeedSource(client);

        var items = await source.GetAsync(TenantId, CancellationToken.None);

        var item = Assert.Single(items);
        var paymentItem = Assert.IsType<PaymentFeedItem>(item);
        Assert.Equal(payment.PaymentId, item.Id);
        Assert.Equal("Vinyasa drop-in", item.Title);
        Assert.Equal(15000, paymentItem.Payment.AmountKopecks);
    }

    [Fact]
    public async Task GetAsync_NoPendingPayments_ReturnsEmpty()
    {
        var client = new FakePaymentClient([]);
        var source = new PaymentsFeedSource(client);

        var items = await source.GetAsync(TenantId, CancellationToken.None);

        Assert.Empty(items);
    }

    [Fact]
    public async Task GetAsync_PassesTheGivenTenantId_ToTheClient()
    {
        var client = new FakePaymentClient([]);
        var source = new PaymentsFeedSource(client);

        await source.GetAsync(TenantId, CancellationToken.None);

        Assert.Equal(TenantId.Value, client.LastTenantId);
    }

    private static HostPaymentView View(string description, long amountKopecks, string clientDisplayName) => new(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", amountKopecks, description, "Pending",
        clientDisplayName, DateTimeOffset.UtcNow, null, null, null, null);

    private sealed class FakePaymentClient(IReadOnlyList<HostPaymentView> pending) : IHostPaymentClient
    {
        public Guid? LastTenantId { get; private set; }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId;
            return Task.FromResult(pending);
        }

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task RefundAsync(Guid tenantId, Guid paymentId, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
