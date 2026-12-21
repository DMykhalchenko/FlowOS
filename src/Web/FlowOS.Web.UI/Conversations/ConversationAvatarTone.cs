// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Conversations;

// Boards InboxChats / DeskChatTeam / DeskChatTeacher (owner 2026-11-07, #9733): a person's avatar in the conversation list is one of five fills, picked
// by the conversation id — the same conversation is the same colour on every device and every visit, and the id alone decides it (no counter, no storage).
public static class ConversationAvatarTone
{
    public const int Count = 5;

    // The first byte of the id's canonical form: Guid bytes do not depend on the machine or the process, unlike string.GetHashCode.
    public static int Of(Guid conversationId) => conversationId.ToByteArray()[0] % Count;
}
