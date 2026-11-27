// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// What the operator does to an existing support thread «Підтримка FlowOS» (DEC-425, D52-X41). Platform may not reference Conversations, so this is the port the composition
/// root fills with the Conversations handlers; it carries no role, no reason and no audit — the handler that calls it has checked the role, required a reason and recorded
/// the entry. A thread that is not a support one is «not found».
/// </summary>
public interface IOperatorSupportThreads
{
    /// <summary>Writes <paramref name="text"/> as the platform into the thread.</summary>
    Task ReplyAsync(PlatformActorId @operator, Guid conversationId, string? text, CancellationToken cancellationToken);

    Task CloseAsync(Guid conversationId, CancellationToken cancellationToken);

    /// <summary>Sets the number of the issue made from the thread, or clears it with null.</summary>
    Task LinkTaskAsync(Guid conversationId, int? number, CancellationToken cancellationToken);
}
