// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

// The per-person choice of how the team chats notify them (DEC-397 item 6). Keyed by the person alone — never by a space.
public interface ITeamChatSettingRepository
{
    Task<TeamChatNotificationSetting?> FindAsync(PlatformActorId person, CancellationToken cancellationToken);

    Task AddAsync(TeamChatNotificationSetting setting, CancellationToken cancellationToken);

    /// <summary>
    /// The level of each of these people, one read: a person with no row reads as <see cref="TeamChatNotificationSetting.Default"/>, so the answer has an entry for EVERY person asked about — the
    /// push handlers never meet a missing key.
    /// </summary>
    Task<IReadOnlyDictionary<PlatformActorId, TeamChatNotifyLevel>> LevelsOfAsync(IReadOnlyCollection<PlatformActorId> people, CancellationToken cancellationToken);

    /// <summary>Erasure (D38-D1): the choice is the person's and goes with the account. Returns how many rows went.</summary>
    Task<int> RemoveOfAsync(PlatformActorId person, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
