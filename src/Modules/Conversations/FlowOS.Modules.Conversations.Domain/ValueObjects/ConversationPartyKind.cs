// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

// Persisted, so every value carries its number: a new kind goes at the END (AGENTS.md → Code Conventions).
public enum ConversationPartyKind
{
    Person = 0,
    Space = 1,
    // DEC-425 (D52-X28): the platform itself, the other side of «Підтримка FlowOS». Appended: the values above are fixed.
    Platform = 2,
}
