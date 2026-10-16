// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The platform basis of «may these two people exchange messages» (ADR-0025 item 3, D24-A0-1): a
/// <c>TeacherStudentEdge</c> between them whose channel is open (INV-REL-007). Declared here so that
/// <c>Conversations</c>, which references only the kernel, can ask without referencing <c>Relationships</c>;
/// <c>Relationships</c> is the only implementation. It is a direct query, never an event: a message is not
/// stored on an asynchronous reaction, and nothing is cached on the conversation.
/// </summary>
public interface IPlatformWriteBasis
{
    /// <summary>
    /// The channel state between the two people. Symmetric — the order of <paramref name="a"/> and
    /// <paramref name="b"/> carries no meaning, because either side may write while a basis exists (D24-Q12).
    /// Two people with edges in both directions are <see cref="ChannelState.Revoked"/> when either channel is
    /// closed: a closed channel is terminal, and an open one in the other direction does not reopen it.
    /// </summary>
    Task<ChannelState> GetAsync(PlatformActorId a, PlatformActorId b, CancellationToken cancellationToken);
}
