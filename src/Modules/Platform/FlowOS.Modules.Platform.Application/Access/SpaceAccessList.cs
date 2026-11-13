// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;

namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>
/// «Доступи» of a space (DEC-257): who owns it and who administers it. A space the migration left with no owner row is owned by every Host of it
/// (<see cref="ISpaceOwnership"/>), so those accounts are the owners here too, and <see cref="Members"/> then holds only the administrators.
/// </summary>
/// <param name="ViewerIsOwner">The viewer may change the list; an administrator reads it only.</param>
public sealed record SpaceAccessList(IReadOnlyList<SpaceMember> Members, IReadOnlyList<PlatformActorId> ImplicitOwners, bool ViewerIsOwner);

public sealed record ListSpaceAccessQuery(TenantId Space, PlatformActorId Viewer);

public sealed class ListSpaceAccessHandler(ISpaceAccessStore store, ISpaceAuthority authority, ISpaceOwnership ownership)
{
    public async Task<SpaceAccessList> HandleAsync(ListSpaceAccessQuery query, CancellationToken cancellationToken)
    {
        if (!await authority.IsOwnerOrAdminAsync(query.Viewer, query.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.NotAMember);

        var members = await store.ListMembersAsync(query.Space, cancellationToken).ConfigureAwait(false);
        var implicitOwners = members.Any(m => m.Role == SpaceRole.Owner)
            ? []
            : (await authority.GetOwnersAndAdminsAsync(query.Space, cancellationToken).ConfigureAwait(false))
                .Where(actor => members.All(m => m.ActorId != actor))
                .ToList();

        var viewerIsOwner = await ownership.IsOwnerAsync(query.Viewer, query.Space, cancellationToken).ConfigureAwait(false);
        return new SpaceAccessList(members, implicitOwners, viewerIsOwner);
    }
}
