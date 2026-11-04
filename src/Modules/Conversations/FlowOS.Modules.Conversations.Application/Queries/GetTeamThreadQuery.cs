// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>DEC-397 — a page of the team chat of a space, newest first, and how many messages the reader has not read.</summary>
public sealed record GetTeamThreadQuery(PlatformActorId Reader, TenantId Space, MessageCursor? Before = null, int Take = 30);

public sealed record TeamThreadView(bool Exists, IReadOnlyList<TeamMessageView> Messages, int Unread, TeamConversationId? ChatId = null, TenantId? Space = null, DateTimeOffset? OthersReadUpTo = null);

public sealed class GetTeamThreadHandler
{
    public const int MaxTake = 100;

    private readonly ITeamConversationRepository _chats;
    private readonly TeamAccess _access;

    public GetTeamThreadHandler(ITeamConversationRepository chats, TeamAccess access)
    {
        _chats = chats;
        _access = access;
    }

    public async Task<TeamThreadView> HandleAsync(GetTeamThreadQuery query, CancellationToken cancellationToken)
    {
        // The membership at THIS moment is the access: a teacher who left sees nothing, one who came back sees the whole history.
        await _access.EnsureMemberAsync(query.Reader, query.Space, cancellationToken).ConfigureAwait(false);

        var chat = await _chats.FindBySpaceAsync(query.Space, cancellationToken).ConfigureAwait(false);
        if (chat is null)
            return new TeamThreadView(false, [], 0);

        var take = Math.Clamp(query.Take, 1, MaxTake);
        var messages = await _chats.GetMessagesAsync(query.Space, chat.Id, query.Before, take, cancellationToken).ConfigureAwait(false);
        var mark = await _chats.FindReadMarkAsync(query.Space, chat.Id, query.Reader, cancellationToken).ConfigureAwait(false);
        var unread = await _chats.CountUnreadAsync(query.Space, chat.Id, query.Reader, mark?.ReadUpTo, cancellationToken).ConfigureAwait(false);

        // «Read by at least one other member»: the reader's own message has its second tick when any other member's mark has reached it. Who read is never shown (owner 03.11).
        var othersRead = await _chats.GetLatestOtherReadUpToAsync(query.Space, chat.Id, query.Reader, cancellationToken).ConfigureAwait(false);

        return new TeamThreadView(true, [.. messages.Select(PostTeamMessageHandler.ToView)], unread, chat.Id, query.Space, othersRead);
    }
}
