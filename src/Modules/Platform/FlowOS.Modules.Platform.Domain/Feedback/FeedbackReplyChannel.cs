// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Feedback;

// Where the sender asked to be answered (DEC-328 K-F1): «Telegram · E-mail · Не треба». None is only for a signed-in person; an
// anonymous sender has no other way to be reached, so the endpoint refuses it for them. Unspecified is every message sent before the
// choice existed.
//
// Persisted as a STRING, like FeedbackKind.
public enum FeedbackReplyChannel
{
    Unspecified,
    None,
    Email,
    Telegram,

    // D52-X28 (DEC-425): the signed-in person's answer comes into their conversation «Підтримка FlowOS»; the text they sent is its first message. Appended; persisted as a string, so no migration.
    Conversation,
}
