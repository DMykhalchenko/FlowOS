using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Payments;

namespace FlowOS.Tests.Component;

// #6488 — for tests that render CheckoutPage without exercising the Shop-bound path: no orders to pick
// (FlowShopOrderCheckoutPicker renders its empty state). Explicit rather than an NSubstitute default,
// matching NullClassCheckoutClient.
internal sealed class NullShopOrderCheckoutClient : IShopOrderCheckoutClient
{
    public Task<IReadOnlyList<CheckoutableShopOrderDto>> GetOutstandingOrdersAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CheckoutableShopOrderDto>>([]);

    public Task<IReadOnlySet<Guid>> GetPaidOrderIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> shopOrderIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

    public Task<CollectAndIssueResult> CollectCashAndIssueAsync(TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken)
        => Task.FromResult(new CollectAndIssueResult(0, AlreadyIssued: false));
}
