using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record MilestoneReached(
    TrustLedgerId LedgerId,
    PlatformActorId ActorId,
    TrustMilestone Milestone,
    DateTimeOffset OccurredAt);
