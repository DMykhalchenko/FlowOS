// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The leaders of a space's team chat (DEC-397 items 2–3): a teacher works with the space while they have an <c>Active</c> or <c>Paused</c> collaboration with it (a pause is
/// not a closing), or they lead in it — a row of the space's instructor roster linked to their account. An instructor with no account is never a member. Declared in the
/// kernel so <c>Conversations</c> asks without referencing a sibling module; each fact is implemented by the module that owns it, and the answer is the union. The owner and the
/// administrators of the space are NOT here: they are <see cref="ISpaceAuthority"/>. Asked on every read and send; nothing is cached, so the membership is always the one of this
/// moment — a teacher who left sees nothing, one who returned sees the whole history.
/// </summary>
public interface ISpaceTeamMembers
{
    Task<bool> IsLeaderAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken);

    /// <summary>The leaders of the space this module knows of, each once, in no particular order.</summary>
    Task<IReadOnlyList<PlatformActorId>> GetLeadersAsync(TenantId space, CancellationToken cancellationToken);

    /// <summary>The spaces this person leads in, as far as this module knows — each once. Backs the pinned team-chat row of their list; the membership of a space is still decided by <see cref="IsLeaderAsync"/> on every read.</summary>
    Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId person, CancellationToken cancellationToken);
}
