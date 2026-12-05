// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// #7340 — the limit a subject's plan puts on a countable thing. It asks IProEntitlementQuery rather than reading
// the Subscription a second time, so "who is entitled to Pro" has ONE definition (trial, grace, lapsed and
// cancelled are all decided by Subscription.GrantsPro, in one place) and a quota can never disagree with the
// gate on the same screen. Pro → no limit (null); everyone else → the configured base limit.
//
// Platform states the limit and nothing more: it cannot count the halls or the online classes (it does not own
// them) and keeps no counter, so there is nothing here that can drift from the rows it describes.
public sealed class PlanQuotaQuery : IPlanQuotaQuery
{
    private readonly IProEntitlementQuery _pro;
    private readonly IOptions<PlanQuotaOptions> _options;

    public PlanQuotaQuery(IProEntitlementQuery pro, IOptions<PlanQuotaOptions> options)
    {
        _pro = pro;
        _options = options;
    }

    public async Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken)
        => await _pro.IsProAsync(tenant, cancellationToken).ConfigureAwait(false) ? null : BaseLimit(kind);

    public async Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken)
        => await _pro.IsProAsync(actor, cancellationToken).ConfigureAwait(false) ? null : BaseLimit(kind);

    public int? NewStudioLimit(QuotaKind kind) => BaseLimit(kind);

    // A negative number in configuration is a typo, not a request for "unlimited" (that is null, and only Pro gets
    // it) — it reads as 0, the strictest limit, so a mistyped value fails closed instead of opening the gate.
    private int BaseLimit(QuotaKind kind) => Math.Max(0, kind switch
    {
        QuotaKind.RentableHalls => _options.Value.FreeRentableHalls,
        QuotaKind.OnlineClassesPerWeek => _options.Value.FreeOnlineClassesPerWeek,
        QuotaKind.OnlinePaymentsPerMonth => _options.Value.FreeOnlinePaymentsPerMonth,
        QuotaKind.ShopProducts => _options.Value.FreeShopProducts,
        QuotaKind.WidgetSites => _options.Value.FreeWidgetSites,
        _ => throw new InvalidOperationException("platform.quota_kind_unknown"),
    });
}
