// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Web.Conversations;

// A pinned row of the list (DEC-397 item 8): the team chat of one space the reader belongs to. `ChatId` is null before the space's first message.
public sealed record TeamChatRow(
    Guid SpaceId, string? SpaceName, string? LogoRef, Guid? ChatId, string? LastAuthorName, bool LastIsMine, string? LastText, bool LastIsRedacted,
    DateTimeOffset? LastAt, int Unread);

// `Mentions` are the ids of the people the author chose to mention (DEC-397 item 6) — what the bubble paints green; the text is never parsed for them.
public sealed record TeamChatMessage(
    Guid Id, Guid AuthorId, string? AuthorName, bool IsMine, bool OnBehalfOfSpace, string Text, bool IsRedacted, DateTimeOffset SentAt, MessageCard? Card = null,
    IReadOnlyList<Guid>? Mentions = null);

// A member of the team chat — who «@» offers (board ChatTeamMention): the owners and administrators of the space (`IsSpaceWriter`) and its leaders. A student is never one (INV-PRIV-003).
public sealed record TeamChatMember(Guid Id, string? Name, bool IsSpaceWriter, string? AvatarRef);

// `ChatId` is null while the chat does not exist yet (the first message opens it). `Members` are the first names shown under the title on a wide screen.
public sealed record TeamChatThread(
    Guid? ChatId, Guid SpaceId, string? SpaceName, string? LogoRef, int MemberCount, IReadOnlyList<string> MemberNames,
    IReadOnlyList<TeamChatMessage> Messages, bool HasOlder, string? OlderBeforeToken, int Unread, DateTimeOffset? OthersReadUpTo = null, bool MayWriteForSpace = false,
    IReadOnlyList<TeamChatMember>? Members = null);

// DEC-397 (#9400, layer 3a). What the team-chat screens ask of Conversations, joined with what only Web may join: names, the space's logo and its member count.
// Membership is NOT decided here: every call goes to a handler that asks TeamAccess first. An id that is no team chat and one the reader is not in answer NotFound alike.
// Resolved per operation from a fresh scope (ADR-0014, #2453).
public interface ITeamChatClient
{
    Task<ConversationsResult<IReadOnlyList<TeamChatRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);

    // Whether this id is a team chat the reader belongs to — what `/me/messages/c/{id}` asks before it picks the pane. An id that is none, and one that is not theirs, answer alike: false.
    Task<bool> IsMemberOfChatAsync(Guid actorId, Guid chatId, CancellationToken cancellationToken);

    Task<ConversationsResult<TeamChatThread>> OpenAsync(Guid actorId, Guid chatId, string? olderThanToken, CancellationToken cancellationToken);

    // D52-H1 (#9746) — where `text` occurs in the WHOLE team chat: the hits, newest first. Blank text finds nothing. An id that is no team chat and one the reader is not in answer NotFound alike.
    Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, Guid chatId, string? text, CancellationToken cancellationToken);

    // The thread of a space whose chat does not exist yet: the empty chat a member sees before the first message.
    Task<ConversationsResult<TeamChatThread>> OpenForSpaceAsync(Guid actorId, Guid spaceId, CancellationToken cancellationToken);

    // `mentions` are the people the author chose from the chat's members (DEC-397 item 6; ids, never parsed from the text). A person who is not a member now is dropped by the handler, not an error.
    Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid spaceId, string text, IReadOnlyCollection<Guid> mentions, CancellationToken cancellationToken);

    Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid spaceId, DateTimeOffset readUpTo, CancellationToken cancellationToken);
}
