// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Events;

// DEC-397: a message of a space's team chat. The author is always a person; OnBehalfOfSpace says whether they wrote for the space (an owner or administrator) or as themselves (a teacher).
// Mentions are the people the author chose to mention (item 6): the ONLY ones a team-chat push goes to. An event stored before the field existed reads it as null, which is none.
public sealed record TeamMessagePosted(
    TeamConversationId ConversationId, MessageId MessageId, TenantId TenantId, PlatformActorId Author, bool OnBehalfOfSpace, DateTimeOffset OccurredAtUtc,
    IReadOnlyList<PlatformActorId>? Mentions = null);
