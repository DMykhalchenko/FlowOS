// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Events;

// DEC-397: the team chat of a space came into being with its first message.
public sealed record TeamConversationOpened(TeamConversationId ConversationId, TenantId TenantId, DateTimeOffset OccurredAtUtc);
