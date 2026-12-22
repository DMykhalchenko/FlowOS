// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 §5: the one fact about an account the shell's session is judged by — the security stamp the web already uses — and whether the
// account may sign in at all.
public interface IFirstPartyAccountReader
{
    /// <summary>The account's state, or null when there is none for this person.</summary>
    Task<FirstPartyAccountState?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
