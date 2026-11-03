// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>What one person has read of a space's team chat (DEC-397): one row per reader, so the unread counter is theirs alone. It only moves forward.</summary>
public sealed class TeamReadMark : ITenantOwned
{
    private TeamReadMark() { }

    private TeamReadMark(TeamConversationId conversationId, TenantId tenantId, PlatformActorId reader, DateTimeOffset readUpTo)
    {
        ConversationId = conversationId;
        TenantId = tenantId;
        Reader = reader;
        ReadUpTo = readUpTo;
    }

    public TeamConversationId ConversationId { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId Reader { get; private set; }
    public DateTimeOffset ReadUpTo { get; private set; }

    public static TeamReadMark Start(TeamConversationId conversationId, TenantId tenantId, PlatformActorId reader, DateTimeOffset readUpTo)
        => new(conversationId, tenantId, reader, readUpTo);

    /// <summary>Advances the mark; an older one changes nothing. Returns whether it moved.</summary>
    public bool Advance(DateTimeOffset readUpTo)
    {
        if (readUpTo <= ReadUpTo)
            return false;

        ReadUpTo = readUpTo;
        return true;
    }
}
