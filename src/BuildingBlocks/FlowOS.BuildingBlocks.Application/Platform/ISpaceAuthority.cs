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
/// <para>
/// One contract, two questions (D24-Q21, D24-Q1): «is this person in the space» and «who are the people of the space».
/// The second is what the <c>ActionItem</c> reader and the refund-owed subscriber need (D24-Q9a, D24-Q14); a second
/// contract would have meant two implementations that could disagree about who the people are.
/// </para>
/// </summary>
public interface ISpaceAuthority
{
    Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);

    /// <summary>The owner and the administrators of the space, each once, in no particular order. Empty for a space with none.</summary>
    Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken);

    /// <summary>
    /// The spaces this person owns or administers, each once — read from the account, never from the claim of the role they are acting in (#8024):
    /// the facet of a teacher carries no tenant, and the same person is still the owner of their studio. Empty for a person who is in none.
    /// </summary>
    Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
