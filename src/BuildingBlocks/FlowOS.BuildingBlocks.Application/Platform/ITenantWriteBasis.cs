// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The tenant basis of «may this space write to this person» (ADR-0025 item 3, D24-A0-1, DEC-153): the person is a
/// CRM client of that studio and has an account. Declared in the kernel so that <c>Conversations</c> can ask without
/// referencing CRM; <c>CRM</c> is the only implementation, because «is this person a client of that studio» is
/// CRM's knowledge. It is not <see cref="ICrmLinkedClientIdsResolver"/>, which maps an actor to the clients of every
/// tenant and whose empty answer means «unknown», not «no».
/// </summary>
public interface ITenantWriteBasis
{
    /// <summary>
    /// True when <paramref name="person"/> is a linked CRM client of <paramref name="space"/> that the studio has not
    /// blocked and whose data has not been erased. An inactive client still counts: the studio's relationship with
    /// them has not ended. A person with no linked client is never a party to a studio's conversation (ADR-0025 item 5).
    /// </summary>
    Task<bool> IsLinkedClientAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken);
}
