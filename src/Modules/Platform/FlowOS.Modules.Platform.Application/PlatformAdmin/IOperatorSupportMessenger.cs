// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// The operator's message into the thread «Підтримка FlowOS» of a space or a person (DEC-425). Platform may not reference Conversations, so this is the port the composition root
/// fills with the Conversations command; it carries no role and no audit — the handler that calls it has checked the role, required a reason and recorded the entry.
/// </summary>
public interface IOperatorSupportMessenger
{
    /// <summary>Writes <paramref name="text"/> as the platform to the owners and administrators of <paramref name="space"/>; returns the conversation's id.</summary>
    Task<Guid> SendToSpaceAsync(PlatformActorId @operator, TenantId space, string? text, CancellationToken cancellationToken);

    /// <summary>Writes <paramref name="text"/> as the platform to <paramref name="person"/>; returns the conversation's id.</summary>
    Task<Guid> SendToPersonAsync(PlatformActorId @operator, PlatformActorId person, string? text, CancellationToken cancellationToken);
}
