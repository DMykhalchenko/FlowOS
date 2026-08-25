// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Events;

// None of these carry TokenValue — the raw token is a bearer secret for the feed URL and must never
// reach a domain-event consumer, log line, or replay.
public sealed record TenantFeedTokenIssued(
    TenantId TenantId,
    TenantFeedTokenId FeedTokenId,
    FeedKind Kind,
    DateTimeOffset OccurredAt);

public sealed record TenantFeedTokenRotated(
    TenantId TenantId,
    TenantFeedTokenId FeedTokenId,
    FeedKind Kind,
    DateTimeOffset OccurredAt);

public sealed record TenantFeedTokenDisabled(
    TenantId TenantId,
    TenantFeedTokenId FeedTokenId,
    FeedKind Kind,
    DateTimeOffset OccurredAt);
