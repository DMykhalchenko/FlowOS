// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Events;

public sealed record ConversationStarted(
    ConversationId ConversationId,
    ConversationParty PartyA,
    ConversationParty PartyB,
    DateTimeOffset OccurredAtUtc);
