// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Events;

public sealed record ConversationRead(
    ConversationId ConversationId,
    ConversationParty Party,
    DateTimeOffset ReadUpToUtc,
    DateTimeOffset OccurredAtUtc);
