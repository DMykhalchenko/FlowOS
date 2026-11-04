// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// The team chat of a space (DEC-397): ONE per space, with many parties — the space (written for by its owner and administrators, DEC-257) and every leader of the space who
/// has an account. It is NOT a kind of <see cref="Conversation"/> (that one is two-party all the way down) and it belongs to one space, so it is <see cref="ITenantOwned"/>.
/// Who is a member is NOT stored here: it is derived from the space's collaborations and roster at the moment of reading and sending (DEC-397 item 3), asked by the caller
/// through the kernel contract, so the aggregate holds no member list to drift. Domain refusals are <see cref="InvalidOperationException"/> with <c>conversations.*</c> keys.
/// </summary>
public sealed class TeamConversation : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    private TeamConversation() { }

    private TeamConversation(TeamConversationId id, TenantId tenantId, DateTimeOffset startedAt)
    {
        Id = id;
        TenantId = tenantId;
        StartedAt = startedAt;
    }

    public TeamConversationId Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? LastMessageAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public static TeamConversation Open(TenantId tenantId, DateTimeOffset now)
    {
        var conversation = new TeamConversation(TeamConversationId.New(), tenantId, now);
        conversation._domainEvents.Add(new TeamConversationOpened(conversation.Id, tenantId, now));
        return conversation;
    }

    /// <summary>
    /// Stores a message. The caller has already checked that <paramref name="author"/> is a member now (a teacher, or the owner or an administrator of the space) and, for
    /// <paramref name="onBehalfOfSpace"/>, that they are the latter — roles are not this module's knowledge. The author is always stored.
    /// </summary>
    public TeamMessage Post(
        PlatformActorId author, bool onBehalfOfSpace, string? text, DateTimeOffset now, MessageContext? context = null, IReadOnlyCollection<PlatformActorId>? mentions = null)
    {
        // The caller has already kept only people who are members now (roles are not this module's knowledge); here a mention is made canonical: each person once, never the author, in the order chosen.
        var mentioned = new List<PlatformActorId>();
        foreach (var person in mentions ?? [])
            if (person != author && !mentioned.Contains(person))
                mentioned.Add(person);

        if (mentioned.Count > TeamMessage.MaxMentions)
            throw new InvalidOperationException("conversations.team_too_many_mentions");

        var message = TeamMessage.Create(Id, TenantId, author, onBehalfOfSpace, MessageText.Create(text), now, context, mentioned);
        LastMessageAt = now;
        _domainEvents.Add(new TeamMessagePosted(Id, message.Id, TenantId, author, onBehalfOfSpace, now, mentioned));
        return message;
    }
}
