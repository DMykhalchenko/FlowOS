// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;

namespace FlowOS.Modules.Shop.Application.Quotas;

// D52-X66 / DEC-433 (#12216) — the product limit that replaces the Pro-only shop. Platform states the limit (QuotaKind.ShopProducts) and counts nothing;
// Shop owns what is counted: the products on sale. Nothing is hidden or taken down when the limit is passed (a studio that had more before stays as it is) —
// only a NEW place on the shelf is refused. With Release.Platform.ProLimits off nothing here applies: the endpoint's Pro gate is the whole rule.
public sealed class ShopProductQuota
{
    private readonly IProductRepository _products;
    private readonly IReleaseFlagGate _flags;
    private readonly IPlanQuotaQuery _quota;

    public ShopProductQuota(IProductRepository products, IReleaseFlagGate flags, IPlanQuotaQuery quota)
    {
        _products = products;
        _flags = flags;
        _quota = quota;
    }

    public bool LimitsOn => _flags.IsEnabled(ReleaseFlags.PlatformProLimits);

    public async Task<ShopProductQuotaReading> ReadAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        var limit = await _quota.LimitAsync(tenant, QuotaKind.ShopProducts, cancellationToken).ConfigureAwait(false);
        if (limit is null)
            return new ShopProductQuotaReading(null, 0);

        var used = await _products.CountAvailableByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        return new ShopProductQuotaReading(limit, used);
    }

    // Called when a product would take a place on the shelf: a new one on sale, or a discontinued one put back.
    public async Task EnsureRoomAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        if (!LimitsOn)
            return;

        if ((await ReadAsync(tenant, cancellationToken).ConfigureAwait(false)).IsReached)
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededShopProducts);
    }
}
