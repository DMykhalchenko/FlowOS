// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>A space's own Meta dataset. One row per space.</summary>
public sealed class SpaceAdsConversionConnection : AdsConversionConnection, ITenantOwned
{
    public TenantId TenantId { get; private set; }

    private SpaceAdsConversionConnection() { }

    public static SpaceAdsConversionConnection For(TenantId tenantId) => new() { TenantId = tenantId };

    private protected override object Connected(string datasetId, AcceptedProcessingTerms terms, DateTimeOffset now) =>
        new SpaceAdsConversionsConnected(TenantId, datasetId, terms.Version, terms.AcceptedByUserId, now);

    private protected override object Disconnected(DateTimeOffset now) => new SpaceAdsConversionsDisconnected(TenantId, now);
}
