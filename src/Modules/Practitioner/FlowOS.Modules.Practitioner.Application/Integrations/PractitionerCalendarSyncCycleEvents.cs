// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Integrations;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4436) —
// application-layer, cycle-level events summarizing the OUTCOME of one push-sync adapter-call attempt
// (#4434 — one SlotInstructorAssignedPractitionerCalendarSyncHandler/ClassCancelledPractitionerCalendarSyncHandler
// invocation) or one pull-sync run (#4435 — one PractitionerCalendarPullSyncJob pass, per integration).
// Separate and additive to PractitionerIntegration's own aggregate events (Connected/Degraded/etc, raised
// via its own IHasDomainEvents from StartSync/MarkSyncCompleted/MarkDegraded): those describe an
// INTEGRATION STATE TRANSITION, these describe a SYNC CYCLE's result, so they are published directly
// through IPractitionerCalendarSyncEventPublisher rather than riding PractitionerIntegration's own
// DomainEvents collection.
public sealed record PractitionerCalendarSyncCompleted(
    PlatformActorId ActorId,
    PractitionerIntegrationId IntegrationId,
    int SessionsPushed,
    int BusyBlocksDetected,
    int ConflictsDetected,
    DateTimeOffset OccurredAtUtc);

public sealed record PractitionerCalendarSyncFailed(
    PlatformActorId ActorId,
    PractitionerIntegrationId IntegrationId,
    string Reason,
    DateTimeOffset OccurredAtUtc);
