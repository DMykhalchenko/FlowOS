// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;

namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>
/// The people of a space and the account facts that make their access real. An administrator holds the Host role with the space as their
/// home tenant, so every existing StudioStaff gate keeps working; <see cref="SpaceMember"/> says which of the two a Host is. Both change in
/// one <see cref="SaveChangesAsync"/>, so a role without its row, or the reverse, cannot be stored.
/// </summary>
public interface ISpaceAccessStore
{
    Task<PlatformActorId?> FindActorByEmailAsync(string email, CancellationToken cancellationToken);

    Task<SpaceMember?> FindMemberAsync(TenantId space, PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>The person already has a home space other than this one.</summary>
    Task<bool> HasOtherSpaceAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);

    Task<IReadOnlyList<SpaceMember>> ListMembersAsync(TenantId space, CancellationToken cancellationToken);

    void Add(SpaceMember member);

    void Remove(SpaceMember member);

    /// <summary>Gives the account the Host role and the space as its home tenant, and ends its sessions so the new claims are read.</summary>
    Task GrantStaffAccessAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);

    /// <summary>Takes both away again, and ends the account's sessions so the old claims are not carried on.</summary>
    Task RevokeStaffAccessAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Runs saves that must all commit or none; the delegate may be run again after a transient failure.</summary>
    Task InTransactionAsync(Func<Task> saves, CancellationToken cancellationToken);
}
