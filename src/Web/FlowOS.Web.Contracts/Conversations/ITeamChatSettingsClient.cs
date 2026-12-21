// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Web.Conversations;

// #9400 (DEC-397 item 6, board NotifSettingsTeam) — the person's own choice of how the team chats of their spaces notify them: «без звуку · лише згадки · усі».
//
// The row exists only for a person who IS in a team chat (an owner, an administrator or a leader of a space). A student is never in one (INV-PRIV-003), so for them the read answers null and the write
// answers NotFound — the settings screen draws nothing and the store gets no row, and nothing says that a team chat exists.
//
// Resolved per operation from a fresh scope (ADR-0014, #2453): the settings body loads on a circuit beside other components.
public interface ITeamChatSettingsClient
{
    /// <summary>The person's level, or null when they are in no team chat. `spaceIds` is only a HINT (the claim of the active role): the team client asks the authority.</summary>
    Task<TeamChatNotifyLevel?> GetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);

    Task<ConversationsResult<bool>> SetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, TeamChatNotifyLevel level, CancellationToken cancellationToken);
}
