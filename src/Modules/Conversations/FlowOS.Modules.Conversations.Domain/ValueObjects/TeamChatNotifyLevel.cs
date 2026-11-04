// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// How loudly a person wants the team chats of their spaces to speak (DEC-397 item 6, owner 2026-11-03, board NotifSettingsTeam). Persisted as its NAME, so a value can be added without
/// renumbering. The unread counter in the list is always there, whatever the level; the level decides only what pushes.
/// </summary>
public enum TeamChatNotifyLevel
{
    /// <summary>«без звуку» — no push for an ordinary message; the counter only. A MENTION still pushes (board ChatTeamMention, owner 2026-11-03): it is somebody calling this person by name.</summary>
    Muted,

    /// <summary>«лише згадки» — a push only when the person is mentioned. The default of a person who never chose.</summary>
    MentionsOnly,

    /// <summary>«усі» — a push for every message of a team chat they are in (a mention is one push, not two).</summary>
    All,
}
