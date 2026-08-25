// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001 (#4432). One row per busy interval a pull-sync
// found on the practitioner's own personal Google Calendar (google-calendar-blueprint.md Pattern B).
//
// IPlatformOwned, not ITenantOwned: a practitioner's personal calendar's busy periods apply to every
// studio they collaborate with, not to one — the same portable-identity reasoning that keeps
// PractitionerIntegration itself platform-scoped. Unlike PractitionerCalendarSyncRecord, there is no
// per-tenant session to pin this to.
//
// Fields are deliberately limited to the interval and provenance — StartUtc, EndUtc, DetectedAtUtc — per
// Pattern B's strict personal-calendar privacy rule: FlowOS never stores a busy block's title,
// description, attendees, or location, so there is nothing to leak even by a future bug. See
// PractitionerCalendarBusyBlockTests.CarriesNoCalendarContentFields for the enforcement.
public sealed class PractitionerCalendarBusyBlock : IPlatformOwned
{
    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PractitionerIntegrationId PractitionerIntegrationId { get; private set; }
    public DateTimeOffset StartUtc { get; private set; }
    public DateTimeOffset EndUtc { get; private set; }
    public DateTimeOffset DetectedAtUtc { get; private set; }

    private PractitionerCalendarBusyBlock() { } // for EF Core materialisation

    private PractitionerCalendarBusyBlock(
        Guid id,
        PlatformActorId actorId,
        PractitionerIntegrationId practitionerIntegrationId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        DateTimeOffset detectedAtUtc)
    {
        Id = id;
        ActorId = actorId;
        PractitionerIntegrationId = practitionerIntegrationId;
        StartUtc = startUtc;
        EndUtc = endUtc;
        DetectedAtUtc = detectedAtUtc;
    }

    public static PractitionerCalendarBusyBlock Create(
        PlatformActorId actorId,
        PractitionerIntegrationId practitionerIntegrationId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        DateTimeOffset detectedAtUtc)
    {
        if (endUtc <= startUtc)
            throw new InvalidOperationException("practitioner_calendar_busy_block.end_before_start");

        return new PractitionerCalendarBusyBlock(Guid.NewGuid(), actorId, practitionerIntegrationId, startUtc, endUtc, detectedAtUtc);
    }
}
