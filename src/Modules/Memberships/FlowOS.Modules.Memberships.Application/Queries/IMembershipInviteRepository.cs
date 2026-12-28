// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipInviteRepository
{
    /// <summary>By the code alone, in whichever space: the holder of the link is not a reader of that space.</summary>
    Task<MembershipInvite?> FindByCodeAsync(GiftCode code, CancellationToken cancellationToken);

    /// <summary>The links a person made or used, in every space — what an account merge moves.</summary>
    Task<IReadOnlyList<MembershipInvite>> GetByActorAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task AddAsync(MembershipInvite invite, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
