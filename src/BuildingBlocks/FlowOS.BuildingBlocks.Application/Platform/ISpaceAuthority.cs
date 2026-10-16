// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// «Is this person the owner or an administrator of that space» (DEC-257) — the right to write, or read, on behalf of a
/// space. It is not a write basis (<see cref="IPlatformWriteBasis"/>, <see cref="ITenantWriteBasis"/> answer whether the TWO
/// PARTIES may exchange messages): roles are not the knowledge of <c>Relationships</c> or of CRM, and a module that references
/// only the kernel — <c>Conversations</c> — needs to ask. Today a studio has one role, <c>FlowOSRoles.Host</c>, and no second
/// person (DEC-257 item 3; #7435), so the implementation answers «is a Host account of that tenant»; when «Доступи» exist it
/// answers by owner and administrators, and no caller changes.
/// </summary>
public interface ISpaceAuthority
{
    Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);
}
