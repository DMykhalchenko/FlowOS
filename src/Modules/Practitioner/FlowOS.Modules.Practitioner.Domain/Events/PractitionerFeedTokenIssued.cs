// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Feeds;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// Never carries TokenValue — the raw token is a bearer secret for the feed URL, and a domain event may
// be logged or replayed to consumers that must never learn it (mirrors PractitionerIntegration's
// OAuthCredential exclusion from PractitionerIntegrationConnected).
public sealed record PractitionerFeedTokenIssued(
    PlatformActorId ActorId,
    PractitionerFeedTokenId FeedTokenId,
    FeedKind Kind,
    DateTimeOffset OccurredAt);
