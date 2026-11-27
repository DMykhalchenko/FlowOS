// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// The operator's message into the space's thread «Підтримка FlowOS» (DEC-425). Platform may not reference Conversations, so this is the port the composition root
/// fills with the Conversations command; it carries no role and no audit — the handler that calls it has checked the role, required a reason and recorded the entry.
/// </summary>
public interface IOperatorSupportMessenger
{
    /// <summary>Writes <paramref name="text"/> as the platform to the owners and administrators of <paramref name="space"/>; returns the conversation's id.</summary>
    Task<Guid> SendToSpaceAsync(PlatformActorId @operator, TenantId space, string? text, CancellationToken cancellationToken);
}
