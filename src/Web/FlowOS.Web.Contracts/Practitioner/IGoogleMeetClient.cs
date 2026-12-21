// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// DEC-406 (#10259), boards EventWhereOnlineMeet*: the Google Meet link of an online class, made when the class is saved. An online class cannot exist without its link (INV-SCH-008, and the
// database check ck_schedule_slots_online_link), so the order is: make the event with its Meet request in the instructor's calendar → take the link → create the class carrying it → record
// the event as synced, which the class's own calendar push then finds and skips. A failure at the first step creates nothing; a failure after it removes the event again.
public enum GoogleMeetFailure
{
    // The instructor has no usable Google connection.
    NotConnected,
    // The calendar to write to could not be made, or the token could not be used.
    Unavailable,
    // Google refused (the scope, the event) — a retry would be refused again.
    Refused,
    // Google accepted but gave no link in the time we waited, or failed for a reason that may pass.
    Failed,
}

public sealed record GoogleMeetCreated(string Url, PractitionerIntegrationId IntegrationId, string EventId, string CalendarId, bool UsesAppCalendar);

public sealed record GoogleMeetResult(GoogleMeetCreated? Created, GoogleMeetFailure? Failure)
{
    public static GoogleMeetResult Ok(GoogleMeetCreated created) => new(created, null);

    public static GoogleMeetResult Fail(GoogleMeetFailure failure) => new(null, failure);
}

public interface IGoogleMeetClient
{
    // Hidden with the release flag off; Unavailable when the person has no usable Google connection; Available otherwise. A database read, no call to Google.
    Task<GoogleMeetChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // Makes the event with its Meet request in the instructor's calendar and returns the link. Nothing exists in FlowOS yet.
    // `slotId` is the id the class WILL be born with: the event is made under the event id derived from it (GoogleEventIds), so the class's own calendar push cannot add a second one.
    Task<GoogleMeetResult> CreateAsync(PlatformActorId instructor, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);

    // The class now exists: record its event as synced, so the push of the class to the calendar skips it (no second event).
    Task RecordAsync(TenantId? tenantId, Guid slotId, GoogleMeetCreated created, CancellationToken cancellationToken);

    // The class could not be created after the event was: remove the event again. Best effort — a failure here is logged by the caller, never thrown.
    Task DiscardAsync(PlatformActorId instructor, GoogleMeetCreated created, CancellationToken cancellationToken);
}
