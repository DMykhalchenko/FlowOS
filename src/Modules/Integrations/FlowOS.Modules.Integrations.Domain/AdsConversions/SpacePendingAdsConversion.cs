// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>A conversion to tell a space's dataset.</summary>
public sealed class SpacePendingAdsConversion : PendingAdsConversion, ITenantOwned
{
    public TenantId TenantId { get; private set; }

    private SpacePendingAdsConversion() { }

    public static SpacePendingAdsConversion Of(TenantId tenantId, Guid visitorKey, AdsConversionKind kind, Guid subjectId, DateTimeOffset now)
    {
        var conversion = new SpacePendingAdsConversion { TenantId = tenantId };
        conversion.Record(visitorKey, kind, subjectId, now);
        return conversion;
    }
}
