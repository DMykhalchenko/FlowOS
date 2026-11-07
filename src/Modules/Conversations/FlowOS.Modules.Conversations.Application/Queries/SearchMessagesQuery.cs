// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>
/// D52-H1 (#9746) — what a search inside ONE chat asks: where the text occurs in the whole thread, not only in the page the reader has loaded. The answer is the position of
/// every match (instant and id, the pair the pages are cut by), newest first, so the screen can count them, step through them and load what lies between.
/// </summary>
public sealed record SearchMessagesQuery(PlatformActorId Reader, ConversationParty As, ConversationId ConversationId, string? Text);

/// <summary>The rules every chat search shares: what a query is, and how many matches one answer carries.</summary>
public static class ChatSearchText
{
    /// <summary>A search that finds more than this is cut: the screen steps through matches, and a thousand are no more useful than five hundred.</summary>
    public const int MaxHits = 500;

    /// <summary>A longer query cannot be a word the person remembers; it is cut, not refused.</summary>
    public const int MaxLength = 200;

    /// <summary>The text to look for, or null when there is nothing to look for (blank): a search of nothing finds nothing and does not read the store.</summary>
    public static string? Normalize(string? raw)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;

        return text.Length > MaxLength ? text[..MaxLength] : text;
    }
}

/// <summary>
/// A conversation of two, searched as the party the reader acts as. **Reading is by participant** (INV-PRIV-003), exactly as <see cref="GetMessagesHandler"/>: a conversation
/// that does not exist and one the party is not in answer the same way, and nothing is read before that is settled.
/// </summary>
public sealed class SearchMessagesHandler
{
    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;

    public SearchMessagesHandler(IConversationRepository conversations, PartyAccess access)
    {
        _conversations = conversations;
        _access = access;
    }

    public async Task<IReadOnlyList<MessageCursor>> HandleAsync(SearchMessagesQuery query, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(query.Reader, query.As, cancellationToken).ConfigureAwait(false);

        _ = await _conversations
            .FindForParticipantAsync(query.ConversationId, query.As, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);

        return ChatSearchText.Normalize(query.Text) is not { } text
            ? []
            : await _conversations.SearchMessagesAsync(query.ConversationId, text, ChatSearchText.MaxHits, cancellationToken).ConfigureAwait(false);
    }
}
