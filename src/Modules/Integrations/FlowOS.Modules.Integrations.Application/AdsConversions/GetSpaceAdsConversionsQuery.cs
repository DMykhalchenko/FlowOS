// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public sealed record GetSpaceAdsConversionsQuery(TenantId TenantId, PlatformActorId ActorId);

public sealed class GetSpaceAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;
    private readonly ISpaceAuthority _authority;

    public GetSpaceAdsConversionsHandler(IAdsConversionConnectionRepository connections, ISpaceAuthority authority)
    {
        _connections = connections;
        _authority = authority;
    }

    /// <summary>Null for a person who is neither the owner nor an administrator of the space.</summary>
    public async Task<AdsConversionsView?> HandleAsync(GetSpaceAdsConversionsQuery query, CancellationToken cancellationToken)
    {
        if (!await _authority.IsOwnerOrAdminAsync(query.ActorId, query.TenantId, cancellationToken).ConfigureAwait(false))
            return null;

        return AdsConversionsView.Of(await _connections.FindForSpaceAsync(query.TenantId, cancellationToken).ConfigureAwait(false));
    }
}
