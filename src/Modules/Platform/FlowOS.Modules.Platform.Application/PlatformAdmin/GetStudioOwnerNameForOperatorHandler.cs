// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record GetStudioOwnerNameForOperatorQuery(OperatorContext Operator, Guid StudioId, Guid OwnerAccountId);

/// <summary>
/// «Власник» of the operator's studio card (#7555 layer 6): the name of one of the studio's OWNERS. The account the caller names is checked against the studio's own
/// owner list, so this is never a way to read the name of an arbitrary person; one that is not an owner of the studio answers null, as a person with no profile does.
/// Writes no audit entry of its own — it is composed into the studio detail, whose opening this module has already recorded.
/// </summary>
public sealed class GetStudioOwnerNameForOperatorHandler
{
    private readonly IPlatformAdminStudioRepository _studios;
    private readonly IStudioOwnerNameReader _names;

    public GetStudioOwnerNameForOperatorHandler(IPlatformAdminStudioRepository studios, IStudioOwnerNameReader names)
    {
        _studios = studios;
        _names = names;
    }

    public async Task<string?> HandleAsync(GetStudioOwnerNameForOperatorQuery query, CancellationToken cancellationToken)
    {
        var owners = await _studios.ListOwnersAsync(query.StudioId, GetStudioForOperatorHandler.OwnerCap, cancellationToken).ConfigureAwait(false);
        if (owners.Items.All(o => o.AccountId != query.OwnerAccountId))
            return null;

        var name = await _names.ReadAsync(PlatformActorId.From(query.OwnerAccountId), cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }
}
