// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>D52-H1 (#9746) — the search of <see cref="SearchMessagesQuery"/> inside a team chat, by the chat's own id, the address `/me/messages/c/{id}` carries.</summary>
public sealed record SearchTeamMessagesQuery(PlatformActorId Reader, TeamConversationId Chat, string? Text);

/// <summary>
/// An id that is no team chat and an id of a chat the reader is not a member of answer the SAME way and do the same work, as <see cref="GetTeamThreadByIdHandler"/>: for an
/// unknown id the membership is still asked, of a space drawn at random, so neither the message nor the cost tells «does not exist» from «not yours» (INV-PRIV-003).
/// </summary>
public sealed class SearchTeamMessagesHandler
{
    private readonly ITeamConversationRepository _chats;
    private readonly TeamAccess _access;

    public SearchTeamMessagesHandler(ITeamConversationRepository chats, TeamAccess access)
    {
        _chats = chats;
        _access = access;
    }

    public async Task<IReadOnlyList<MessageCursor>> HandleAsync(SearchTeamMessagesQuery query, CancellationToken cancellationToken)
    {
        var chat = await _chats.FindByIdAsync(query.Chat, cancellationToken).ConfigureAwait(false);
        if (chat is null)
        {
            _ = await _access.RoleAsync(query.Reader, TenantId.New(), cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);
        }

        // The membership at THIS moment is the access, as for reading the thread: a teacher who left finds nothing, one who came back searches the whole history.
        await _access.EnsureMemberAsync(query.Reader, chat.TenantId, cancellationToken).ConfigureAwait(false);

        return ChatSearchText.Normalize(query.Text) is not { } text
            ? []
            : await _chats.SearchMessagesAsync(chat.TenantId, chat.Id, text, ChatSearchText.MaxHits, cancellationToken).ConfigureAwait(false);
    }
}
