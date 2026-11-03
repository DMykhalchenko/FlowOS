// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The teacher basis of «may this space and this teacher write to each other» (DEC-397 item 1, #9400): the teacher works
/// with the space — an <c>Active</c> collaboration with it, or they lead in it. Declared in the kernel so that
/// <c>Conversations</c> can ask without referencing a sibling module; each fact is implemented by the module that owns it
/// (<c>Practitioner</c>: the collaboration; <c>Scheduling</c>: the studio's instructor linked to an account), and the
/// answer is «any of them». An instructor with no account is never a party (D24-I3), so an unlinked row answers false.
/// Asked on every send, like <see cref="ITenantWriteBasis"/>; nothing is cached.
/// </summary>
public interface ISpaceTeacherWriteBasis
{
    Task<bool> WorksWithSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken);
}
