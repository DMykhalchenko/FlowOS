// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Booking.Application.Quotas;

// D52-X66 / DEC-433 (#12216) — the site limit that replaces the Pro-only booking widget. Platform states the limit (QuotaKind.WidgetSites) and counts
// nothing; Booking owns what is counted: the sites declared in the studio's settings. A studio that declared more before keeps them all — only a NEW
// site past the limit is refused, and the widget keeps rendering on every declared one. With Release.Platform.ProLimits off the widget is Pro-only as before.
public sealed class WidgetSiteQuota
{
    private readonly IReleaseFlagGate _flags;
    private readonly IPlanQuotaQuery _quota;
    private readonly IProEntitlementQuery _entitlements;

    public WidgetSiteQuota(IReleaseFlagGate flags, IPlanQuotaQuery quota, IProEntitlementQuery entitlements)
    {
        _flags = flags;
        _quota = quota;
        _entitlements = entitlements;
    }

    public bool LimitsOn => _flags.IsEnabled(ReleaseFlags.PlatformProLimits);

    // May the widget be used at all: with the limits on, every studio; without them, a Pro one.
    public async Task<bool> MayUseAsync(TenantId tenant, CancellationToken cancellationToken) =>
        LimitsOn || await _entitlements.IsProAsync(tenant, cancellationToken).ConfigureAwait(false);

    public async Task<WidgetSiteQuotaReading> ReadAsync(TenantId tenant, int declaredSites, CancellationToken cancellationToken)
    {
        var limit = await _quota.LimitAsync(tenant, QuotaKind.WidgetSites, cancellationToken).ConfigureAwait(false);
        return limit is null ? new WidgetSiteQuotaReading(null, 0) : new WidgetSiteQuotaReading(limit, declaredSites);
    }

    public async Task EnsureRoomAsync(TenantId tenant, int declaredSites, CancellationToken cancellationToken)
    {
        if (!LimitsOn)
            return;

        if ((await ReadAsync(tenant, declaredSites, cancellationToken).ConfigureAwait(false)).IsReached)
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededWidgetSites);
    }
}

// A studio's declared widget sites against its limit (DEC-433). `Limit` null is a studio with no limit (Pro); then nothing was counted and `Used` is 0.
public readonly record struct WidgetSiteQuotaReading(int? Limit, int Used)
{
    public bool IsReached => Limit is { } max && Used >= max;
}
