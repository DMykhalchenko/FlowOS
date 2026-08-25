// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Feeds;

// First enable or re-enable after Disable — the handler decides Issue vs Reactivate based on
// whatever row it finds, matching PractitionerFeedToken's own Issue/Reactivate split.
public sealed record EnablePractitionerFeedTokenCommand(PlatformActorId ActorId, FeedKind Kind);

public sealed record PractitionerFeedTokenResult(bool Success, string? SubscribeToken, string? Error);
