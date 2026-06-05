using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record ActRecorded(
    TrustLedgerId LedgerId,
    TrustLedgerEntryId EntryId,
    PlatformActorId ActorId,
    TrustActType ActType,
    decimal EffectiveDelta,
    DateTimeOffset OccurredAt);
