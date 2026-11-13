// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>
/// «Is this person the OWNER of that space» (DEC-257) — the one question the three owner-only areas ask: the tariff and the invoices,
/// the payment providers, deleting the space. Separate from <c>ISpaceAuthority</c> («owner or administrator»), which has many readers and
/// fakes and needs no second question.
/// <para>
/// A space with no owner row yet — made before the mapping, or by a seed that provisions a Host directly — is owned by every Host
/// account of it: nobody loses an area they had. The first owner row ends that reading for the space.
/// </para>
/// </summary>
public interface ISpaceOwnership
{
    Task<bool> IsOwnerAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);
}
