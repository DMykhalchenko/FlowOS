// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>
/// The store of the team chats of spaces (DEC-397). **Every read takes the space**, so a space can never reach another space's chat (the chat is tenant-owned), and there is
/// deliberately no «find by id alone» but the one marked below, which is only a way to learn the space before the membership check. Whether the caller may read it at all is decided before any of this, by <see cref="TeamAccess"/>.
/// </summary>
public interface ITeamConversationRepository
{
    /// <summary>The team chat of this space, or null before its first message.</summary>
    Task<TeamConversation?> FindBySpaceAsync(TenantId space, CancellationToken cancellationToken);

    /// <summary>
    /// The one lookup by id alone: it answers only «which space does this chat belong to», so the caller can ask <see cref="TeamAccess"/> about THAT space. Its result never reaches
    /// a caller before the membership check, and a missing chat and a chat of a space the caller is not in must give the same answer.
    /// </summary>
    Task<TeamConversation?> FindByIdAsync(TeamConversationId id, CancellationToken cancellationToken);

    Task AddAsync(TeamConversation conversation, CancellationToken cancellationToken);

    Task AddMessageAsync(TeamMessage message, CancellationToken cancellationToken);

    /// <summary>A page of messages, newest first, strictly older than the cursor when given.</summary>
    Task<IReadOnlyList<TeamMessage>> GetMessagesAsync(TenantId space, TeamConversationId conversation, MessageCursor? before, int take, CancellationToken cancellationToken);

    /// <summary>Where <paramref name="text"/> occurs in the WHOLE team chat (D52-H1, #9746): the position (instant, id) of every message that contains it, newest first, at most <paramref name="take"/>. Ignores case; the text is a literal; a redacted message is never a match. The space is part of the filter, so a chat id of another space reaches nothing.</summary>
    Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(TenantId space, TeamConversationId conversation, string text, int take, CancellationToken cancellationToken);

    /// <summary>Messages of this chat after the reader's mark that the reader did not write — unread is computed, never stored.</summary>
    Task<int> CountUnreadAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, DateTimeOffset? after, CancellationToken cancellationToken);

    /// <summary>The latest «read up to» moment among the OTHER members' marks of this chat, or null when no one else has a mark — what turns one tick into two on the reader's own messages.</summary>
    Task<DateTimeOffset?> GetLatestOtherReadUpToAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, CancellationToken cancellationToken);

    Task<TeamReadMark?> FindReadMarkAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, CancellationToken cancellationToken);

    Task AddReadMarkAsync(TeamReadMark mark, CancellationToken cancellationToken);

    // Erasure and export (D38-D1, D24-Q7): the person's own words in the team chats of EVERY space, by author — the one deliberately cross-space read here, used only for the person's own
    // data. A message is redacted, not deleted, so the thread still makes sense for the others; the person's read marks are theirs alone and go.
    Task<int> RedactMessagesByAuthorAsync(PlatformActorId author, CancellationToken cancellationToken);

    Task<int> RemoveReadMarksOfAsync(PlatformActorId reader, CancellationToken cancellationToken);

    // Erasure (D38-D1, DEC-397 item 6): a mention is the id of a person. Erasing one person clears the mentions they MADE (on their own messages, which are redacted) and takes their id out of the
    // mentions OTHERS made of them — the others' messages stay, the pointer to the erased person goes. Cross-space like the redaction above, and called only from erasure.
    Task<int> ClearMentionsOfAsync(PlatformActorId person, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeamMessage>> GetMessagesByAuthorAsync(PlatformActorId author, int skip, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Two first messages of a space raced: the chat was opened by the other one between our read and our write. The caller reads again.</summary>
public sealed class TeamConversationAlreadyExistsException : Exception
{
    public TeamConversationAlreadyExistsException()
    {
    }

    public TeamConversationAlreadyExistsException(string message)
        : base(message)
    {
    }

    public TeamConversationAlreadyExistsException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Two first marks of one reader raced: the other one stored the mark first. The caller reads again and advances it.</summary>
public sealed class TeamReadMarkAlreadyExistsException : Exception
{
    public TeamReadMarkAlreadyExistsException()
    {
    }

    public TeamReadMarkAlreadyExistsException(string message)
        : base(message)
    {
    }

    public TeamReadMarkAlreadyExistsException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
