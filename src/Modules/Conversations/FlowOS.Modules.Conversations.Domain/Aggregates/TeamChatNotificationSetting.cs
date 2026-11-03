// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// A person's own choice of how the team chats of their spaces notify them (DEC-397 item 6; board NotifSettingsTeam). It belongs to the PERSON, not to a space — a teacher in several spaces has one
/// choice — so it is <see cref="IPlatformOwned"/>, never tenant-owned. A person who never chose has no row and reads as <see cref="Default"/>; a row exists only after a choice, so the table holds
/// no default of its own to drift from the code.
/// </summary>
public sealed class TeamChatNotificationSetting : IPlatformOwned
{
    /// <summary>What a person who never chose gets: a push only when mentioned (owner 2026-11-03).</summary>
    public const TeamChatNotifyLevel Default = TeamChatNotifyLevel.MentionsOnly;

    private TeamChatNotificationSetting() { }

    private TeamChatNotificationSetting(PlatformActorId actorId, TeamChatNotifyLevel level, DateTimeOffset now)
    {
        ActorId = actorId;
        Level = level;
        UpdatedAt = now;
    }

    public PlatformActorId ActorId { get; private set; }

    public TeamChatNotifyLevel Level { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static TeamChatNotificationSetting Create(PlatformActorId actorId, TeamChatNotifyLevel level, DateTimeOffset now)
    {
        if (!Enum.IsDefined(level))
            throw new InvalidOperationException("conversations.team_notify_level_unknown");

        return new TeamChatNotificationSetting(actorId, level, now);
    }

    /// <summary>Idempotent: choosing the level already held changes nothing, not even the time.</summary>
    public void Change(TeamChatNotifyLevel level, DateTimeOffset now)
    {
        if (!Enum.IsDefined(level))
            throw new InvalidOperationException("conversations.team_notify_level_unknown");

        if (level == Level)
            return;

        Level = level;
        UpdatedAt = now;
    }
}
