// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>
/// DEC-397 item 8 — the team chats pinned at the top of a person's list: one per space they belong to. <paramref name="SpacesActedFor"/> are the spaces the caller says the person is
/// an owner or administrator of; they are only candidates, and every candidate — those and the spaces the person leads in — is asked of <see cref="TeamAccess"/> again, so a space the
/// person is not in is simply not listed.
/// </summary>
public sealed record ListTeamChatsQuery(PlatformActorId Reader, IReadOnlyCollection<TenantId> SpacesActedFor);

/// <summary>A pinned row. <c>ChatId</c> is null before the space's first message: the row still shows, and the first message opens the chat.</summary>
public sealed record TeamChatSummary(TenantId Space, TeamConversationId? ChatId, TeamMessageView? Last, int Unread);

public sealed class ListTeamChatsHandler
{
    private readonly ITeamConversationRepository _chats;
    private readonly TeamAccess _access;
    private readonly IReadOnlyList<ISpaceTeamMembers> _members;

    public ListTeamChatsHandler(ITeamConversationRepository chats, TeamAccess access, IEnumerable<ISpaceTeamMembers> members)
    {
        _chats = chats;
        _access = access;
        _members = [.. members];
    }

    public async Task<IReadOnlyList<TeamChatSummary>> HandleAsync(ListTeamChatsQuery query, CancellationToken cancellationToken)
    {
        var candidates = new HashSet<TenantId>(query.SpacesActedFor);
        foreach (var source in _members)
            candidates.UnionWith(await source.GetSpacesOfAsync(query.Reader, cancellationToken).ConfigureAwait(false));

        var rows = new List<TeamChatSummary>();
        foreach (var space in candidates)
        {
            if (await _access.RoleAsync(query.Reader, space, cancellationToken).ConfigureAwait(false) == TeamRole.None)
                continue;

            var chat = await _chats.FindBySpaceAsync(space, cancellationToken).ConfigureAwait(false);
            if (chat is null)
            {
                rows.Add(new TeamChatSummary(space, null, null, 0));
                continue;
            }

            var last = (await _chats.GetMessagesAsync(space, chat.Id, null, 1, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
            var mark = await _chats.FindReadMarkAsync(space, chat.Id, query.Reader, cancellationToken).ConfigureAwait(false);
            var unread = await _chats.CountUnreadAsync(space, chat.Id, query.Reader, mark?.ReadUpTo, cancellationToken).ConfigureAwait(false);
            rows.Add(new TeamChatSummary(space, chat.Id, last is null ? null : PostTeamMessageHandler.ToView(last), unread));
        }

        return rows;
    }
}
