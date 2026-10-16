// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

// Persisted, so every value carries its number: a new kind goes at the END (AGENTS.md → Code Conventions).
public enum ConversationPartyKind
{
    Person = 0,
    Space = 1,
}
