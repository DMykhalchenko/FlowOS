// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Conversations;

// What the conversation screen draws for a message that is about a class (D24-C1). A card is what ONE reader may see of the class — never a
// copy of the class, never what the sender could see.
// `Place` is the hall (or the typed location) and `SpaceName` the studio, both for the line «зал · простір»; an online class has neither — the
// screen says «онлайн» for it (owner, 2026-10-17: the card carries the set of a feed row, and no price).
public sealed record ClassCard(
    Guid ClassId, string Title, DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, string? Place, bool IsCancelled,
    bool IsOnline = false, string? SpaceName = null);

// `Class` null is the unavailable-class label: one answer for a class that does not exist, that is a draft, that is by invitation to
// somebody else, or that this reader has no right to — so the card cannot be used to find out which of those it was.
public sealed record MessageCard(string Kind, ClassCard? Class, TeacherCard? Teacher = null);

// The teacher a message is about (#12156 layer 5b, board ChatSeekResponse): the profile a teacher attaches when they answer a space's request. `Slug` is null when the profile has no public page.
public sealed record TeacherCard(string DisplayName, string? Slug, IReadOnlyList<string> Disciplines, string? City);

// What a sender names when they attach a class to a message.
public sealed record ConversationContextRef(string Kind, Guid Id);

/// <summary>The kinds a conversation message's context card can have; the host's card readers name the same values.</summary>
public static class ConversationCardKinds
{
    public const string Class = "class";
    public const string Teacher = "teacher";
}
