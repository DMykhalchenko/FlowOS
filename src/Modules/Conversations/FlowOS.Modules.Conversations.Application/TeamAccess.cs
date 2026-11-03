// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Conversations.Application;

/// <summary>How a person stands to a space's team chat (DEC-397).</summary>
public enum TeamRole
{
    /// <summary>Not a member: a student, a stranger, a teacher who left, an instructor with no account. Reads and writes nothing.</summary>
    None = 0,

    /// <summary>A teacher the space works with — writes as themselves.</summary>
    Leader = 1,

    /// <summary>The owner or an administrator of the space — writes for it (DEC-257); their name is still stored.</summary>
    SpaceWriter = 2,
}

/// <summary>
/// **The one place the membership of a team chat is decided.** It is derived, asked on EVERY read and send and never stored (DEC-397 item 3): the owner and the administrators
/// come from <see cref="ISpaceAuthority"/>, the leaders from every <see cref="ISpaceTeamMembers"/> (the collaboration, the roster). Checked FIRST by every handler, before any chat
/// is looked up, so a stranger learns nothing about whether it exists; a student is never a member (INV-PRIV-003).
/// </summary>
public sealed class TeamAccess
{
    private readonly ISpaceAuthority _authority;
    private readonly IReadOnlyList<ISpaceTeamMembers> _members;

    public TeamAccess(ISpaceAuthority authority, IEnumerable<ISpaceTeamMembers> members)
    {
        _authority = authority;
        _members = [.. members];
    }

    public async Task<TeamRole> RoleAsync(PlatformActorId person, TenantId space, CancellationToken cancellationToken)
    {
        if (await _authority.IsOwnerOrAdminAsync(person, space, cancellationToken).ConfigureAwait(false))
            return TeamRole.SpaceWriter;

        foreach (var members in _members)
            if (await members.IsLeaderAsync(space, person, cancellationToken).ConfigureAwait(false))
                return TeamRole.Leader;

        return TeamRole.None;
    }

    public async Task<TeamRole> EnsureMemberAsync(PlatformActorId person, TenantId space, CancellationToken cancellationToken)
    {
        var role = await RoleAsync(person, space, cancellationToken).ConfigureAwait(false);
        return role == TeamRole.None ? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant) : role;
    }
}
