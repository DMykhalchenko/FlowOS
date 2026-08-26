// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// TRC-TBD-SCHEDULING-AVAILABILITY (#4479) — one practitioner Unavailable range was recorded into
// Scheduling's own Availability concept. No TenantId: PractitionerAvailability is IPlatformOwned, not
// ITenantOwned (see PractitionerAvailability's own header comment) — an Unavailable range applies across
// every studio the practitioner works with, not to one. Deliberate deviation from the tenant-owned-event
// convention, matching PractitionerIntegrationConnected/Revoked (also platform-scoped, also no TenantId).
public sealed record AvailabilityBlockRecorded(
    PlatformActorId PractitionerId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    DateTimeOffset OccurredAtUtc);
