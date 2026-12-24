// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>#13414 — who offers this person the space, or null when no offer is open (answered, withdrawn, or its maker no longer owns the space).</summary>
public sealed record GetSpaceOwnershipOfferQuery(TenantId Space, PlatformActorId Candidate);

public sealed class GetSpaceOwnershipOfferHandler(ISpaceAccessStore store, ISpaceOwnership ownership)
{
    public async Task<PlatformActorId?> HandleAsync(GetSpaceOwnershipOfferQuery query, CancellationToken cancellationToken)
    {
        var member = await store.FindMemberAsync(query.Space, query.Candidate, cancellationToken).ConfigureAwait(false);
        return member?.OwnershipOfferedBy is { } offeredBy && await ownership.IsOwnerAsync(offeredBy, query.Space, cancellationToken).ConfigureAwait(false)
            ? offeredBy
            : null;
    }
}
