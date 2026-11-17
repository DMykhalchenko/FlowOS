// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

/// <summary>
/// #6488 — the checkout page's optional Shop-order picker: a client's own placed-but-unsettled Shop
/// orders, so the operator can bind a checkout to one instead of only a bare client + free amount.
/// Composed entirely from the existing <see cref="GetOutstandingOrdersInWindowQueryHandler"/> (ADR-0014:
/// resolves it from a fresh <see cref="IServiceScopeFactory"/> child scope rather than constructor-
/// injecting it, the same shape <c>HostPaymentClient.GetOutstandingInWindowAsync</c> already uses) — no
/// new Application-layer query.
/// </summary>
public interface IShopOrderCheckoutClient
{
    Task<IReadOnlyList<CheckoutableShopOrderDto>> GetOutstandingOrdersAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    // The shop orders of the space that still owe money (same look-back): an order absent from this set is paid. The «Магазин» page reads it to say
    // «оплачено» / «оплата при видачі» on a row of «Нові замовлення» without asking Payments order by order.
    Task<IReadOnlySet<Guid>> GetUnpaidOrderIdsAsync(TenantId tenantId, CancellationToken cancellationToken);
}

public sealed record CheckoutableShopOrderDto(
    string SubjectRef, string Description, long OutstandingKopecks, DateTimeOffset CreatedAt);

public sealed class ShopOrderCheckoutClient : IShopOrderCheckoutClient
{
    // #6488 — a Shop order has no "upcoming" half the way a class occurrence does (it is always placed
    // in the past), so this is look-back only. Sized the same way ClassCheckoutClient's own window is:
    // to keep the list short rather than showing the client's whole order history.
    private static readonly TimeSpan LookBack = TimeSpan.FromDays(90);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public ShopOrderCheckoutClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CheckoutableShopOrderDto>> GetOutstandingOrdersAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOutstandingOrdersInWindowQueryHandler>();
        var now = _clock.GetUtcNow();
        var orders = await handler
            .HandleAsync(new GetOutstandingOrdersInWindowQuery(tenantId, now - LookBack, now), cancellationToken)
            .ConfigureAwait(false);

        return orders
            .Where(o => o.ClientId == clientId
                && o.SubjectRef.StartsWith(ShopOrderPaymentOrderId.Prefix, StringComparison.Ordinal))
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new CheckoutableShopOrderDto(o.SubjectRef, o.Description, o.OutstandingKopecks, o.CreatedAt))
            .ToList();
    }

    public async Task<IReadOnlySet<Guid>> GetUnpaidOrderIdsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOutstandingOrdersInWindowQueryHandler>();
        var now = _clock.GetUtcNow();
        var orders = await handler
            .HandleAsync(new GetOutstandingOrdersInWindowQuery(tenantId, now - LookBack, now), cancellationToken)
            .ConfigureAwait(false);

        var unpaid = new HashSet<Guid>();
        foreach (var order in orders)
        {
            if (order.OutstandingKopecks > 0 && ShopOrderPaymentOrderId.TryParseOrderId(order.SubjectRef, out var shopOrderId))
                unpaid.Add(shopOrderId);
        }

        return unpaid;
    }
}
