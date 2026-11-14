// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4434) — push sync
// onto a practitioner's own Google Calendar, driven by Scheduling's SlotInstructorAssigned/ClassCancelled.
// Lives in Web because it composes THREE modules — Scheduling (slot/instructor detail), Practitioner (the
// integration + PractitionerCalendarSyncRecord), Integrations (the IGoogleCalendarAdapter port) — none of
// which may reference one another directly (AGENTS.md). See SyncSlotToPractitionerCalendarCommand's own
// remarks for why this is a Prepare / adapter-call / Complete sequence rather than one self-contained
// Application-layer handler, the way TenantCalendarSyncRecord's consumer (#4426/#4427/#4429) is.
public sealed class SlotInstructorAssignedPractitionerCalendarSyncHandler : IOutboxEventHandler
{

    private readonly GetSlotForEditHandler _slots;
    private readonly GetStudioInstructorsHandler _instructors;
    private readonly PreparePractitionerCalendarSyncHandler _prepare;
    private readonly CompletePractitionerCalendarSyncHandler _complete;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly PractitionerGoogleCalendarCall _calls;
    private readonly IPractitionerCalendarSyncEventPublisher _events;
    private readonly PractitionerFlowOsCalendar _calendar;

    public SlotInstructorAssignedPractitionerCalendarSyncHandler(
        GetSlotForEditHandler slots,
        GetStudioInstructorsHandler instructors,
        PreparePractitionerCalendarSyncHandler prepare,
        CompletePractitionerCalendarSyncHandler complete,
        IGoogleCalendarAdapter adapter,
        PractitionerGoogleCalendarCall calls,
        IPractitionerCalendarSyncEventPublisher events,
        PractitionerFlowOsCalendar calendar)
    {
        _slots = slots;
        _instructors = instructors;
        _prepare = prepare;
        _complete = complete;
        _adapter = adapter;
        _calls = calls;
        _events = events;
        _calendar = calendar;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.SlotInstructorAssigned).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SlotInstructorAssignedPayload>(message.Payload);
        if (payload?.SlotId is null || payload.InstructorId is null)
            throw new InvalidOperationException("outbox.slot_instructor_assigned_unreadable");

        // #4952/DEC-109 — a venue-less slot has no tenant, and this whole sync path is keyed by one:
        // GetSlotForEditQuery and PreparePractitionerCalendarSyncCommand both require a TenantId to look
        // the slot up against a studio roster. A null TenantId is that legitimate venue-less case, not
        // malformed data — there is no studio roster to resolve the instructor's LinkedActorId from.
        if (payload.TenantId is null)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

        var slot = await _slots
            .HandleAsync(new GetSlotForEditQuery(tenantId, new ScheduleSlotId(payload.SlotId.Value)), cancellationToken)
            .ConfigureAwait(false);

        // A slot the tenant no longer has (edge case, not expected in practice) leaves nothing to sync.
        if (slot is null)
            return;

        var instructors = await _instructors.HandleAsync(new GetStudioInstructorsQuery(tenantId), cancellationToken).ConfigureAwait(false);
        var instructor = instructors.FirstOrDefault(i => i.Id == payload.InstructorId.Value);

        // No-op, not an error: an unlinked instructor (no platform identity consented, DEC-032) is an
        // expected, common state — most studio rosters have never linked at all.
        if (instructor?.LinkedActorId is not { } linkedActorId)
            return;

        var prepared = await _prepare
            .HandleAsync(new PreparePractitionerCalendarSyncCommand(new PlatformActorId(linkedActorId), tenantId, slot.Id), cancellationToken)
            .ConfigureAwait(false);

        if (prepared is null)
            return;

        // Anti-corruption boundary (GoogleCalendarEventPayload, #4410): only title/start/end/location ever
        // cross into the Google API call — no booking, student, or payment data has a field to travel in.
        // DEC-406 (#10259): under the class's own event id, so a Google Meet class whose event was made first is refused with a 409 (the insert returns that event) instead of getting a second one.
        var eventPayload = new GoogleCalendarEventPayload(slot.Title, slot.StartUtc, slot.EndUtc, location: "Online", publicDescription: null, eventId: GoogleEventIds.ForSlot(slot.Id));

        // One outbox invocation of this handler is treated as one push-sync cycle (the event-driven push
        // path has no natural batch window the way the 15-minute pull job does — see #4436's own DoD).
        var now = DateTimeOffset.UtcNow;

        // #4570 — a 401 gets exactly one silent refresh and one retry here too. Unlike the pull job this
        // path records no Degraded of its own (the 15-minute sweep owns that lifecycle, see Prepare's
        // remarks), so the outcome only decides what this cycle reports.
        // G3 (#10257): a connection made with the non-sensitive scopes writes to its secondary calendar
        // «FlowOS», created on first use; an older one keeps the primary calendar.
        var target = await _calendar
            .ResolveAsync(prepared.IntegrationId, prepared.UsesAppCalendar, prepared.FlowOsCalendarId, prepared.AccessToken, cancellationToken)
            .ConfigureAwait(false);

        string? googleEventId = null;
        var error = target.Error;
        if (target.CalendarId is { } calendarId)
        {
            var call = await _calls
                .ExecuteAsync(
                    prepared.IntegrationId, prepared.AccessToken,
                    (token, ct) => _adapter.InsertEventAsync(token, calendarId, eventPayload, ct),
                    now, cancellationToken)
                .ConfigureAwait(false);

            googleEventId = call.Outcome is PractitionerGoogleCallOutcome.Succeeded ? call.Value : null;
            error = call.Failure?.Message;
        }

        var recordedCalendarId = prepared.UsesAppCalendar ? target.CalendarId : null;

        await _complete
            .HandleAsync(
                new CompletePractitionerCalendarSyncCommand(tenantId, prepared.IntegrationId, slot.Id, googleEventId, error, recordedCalendarId),
                cancellationToken)
            .ConfigureAwait(false);

        var actorId = new PlatformActorId(linkedActorId);
        if (googleEventId is not null)
            await _events
                .PublishAsync(
                    new PractitionerCalendarSyncCompleted(actorId, prepared.IntegrationId, SessionsPushed: 1, BusyBlocksDetected: 0, ConflictsDetected: 0, now),
                    cancellationToken)
                .ConfigureAwait(false);
        else
            await _events
                .PublishAsync(
                    new PractitionerCalendarSyncFailed(actorId, prepared.IntegrationId, error ?? "unknown_error", now),
                    cancellationToken)
                .ConfigureAwait(false);
    }

    private sealed record SlotInstructorAssignedPayload(GuidValue? TenantId, GuidValue? SlotId, GuidValue? InstructorId, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}

// G3 (#10257) — a class with no studio (an independent teacher's own class, DEC-109) reaches the owner's own
// Google Calendar. SlotInstructorAssigned never fires for it (nobody is assigned from a studio roster), so the
// push is driven by ScheduleCreated, which names the owner. A class that has a studio is left to the handler
// above: this one answers only when the event carries no tenant and a practitioner owner.
public sealed class ScheduleCreatedStudioLessPractitionerCalendarSyncHandler : IOutboxEventHandler
{
    private const int PractitionerOwnerKind = (int)FlowOS.Modules.Scheduling.Domain.ValueObjects.SlotOwnerKind.Practitioner;

    private readonly PreparePractitionerCalendarSyncHandler _prepare;
    private readonly CompletePractitionerCalendarSyncHandler _complete;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly PractitionerGoogleCalendarCall _calls;
    private readonly IPractitionerCalendarSyncEventPublisher _events;
    private readonly PractitionerFlowOsCalendar _calendar;
    private readonly TimeProvider _time;

    public ScheduleCreatedStudioLessPractitionerCalendarSyncHandler(
        PreparePractitionerCalendarSyncHandler prepare,
        CompletePractitionerCalendarSyncHandler complete,
        IGoogleCalendarAdapter adapter,
        PractitionerGoogleCalendarCall calls,
        IPractitionerCalendarSyncEventPublisher events,
        TimeProvider time,
        PractitionerFlowOsCalendar calendar)
    {
        _prepare = prepare;
        _complete = complete;
        _adapter = adapter;
        _calls = calls;
        _events = events;
        _calendar = calendar;
        _time = time;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ScheduleCreatedPayload>(message.Payload);
        if (payload?.SlotId is null || payload.StartUtc is null || payload.EndUtc is null)
            throw new InvalidOperationException("outbox.schedule_created_unreadable");

        if (payload.TenantId is not null || payload.Owner is not { Kind: PractitionerOwnerKind } owner || owner.Id == Guid.Empty)
            return;

        var actorId = new PlatformActorId(owner.Id);
        var prepared = await _prepare
            .HandleAsync(new PreparePractitionerCalendarSyncCommand(actorId, null, payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        if (prepared is null)
            return;

        var eventPayload = new GoogleCalendarEventPayload(
            payload.Title ?? string.Empty, payload.StartUtc.Value, payload.EndUtc.Value,
            location: string.IsNullOrWhiteSpace(payload.Location) ? "Online" : payload.Location, publicDescription: null,
            eventId: GoogleEventIds.ForSlot(payload.SlotId.Value));

        var now = _time.GetUtcNow();
        // G3 (#10257): a connection made with the non-sensitive scopes writes to its secondary calendar
        // «FlowOS», created on first use; an older one keeps the primary calendar.
        var target = await _calendar
            .ResolveAsync(prepared.IntegrationId, prepared.UsesAppCalendar, prepared.FlowOsCalendarId, prepared.AccessToken, cancellationToken)
            .ConfigureAwait(false);

        string? googleEventId = null;
        var error = target.Error;
        if (target.CalendarId is { } calendarId)
        {
            var call = await _calls
                .ExecuteAsync(
                    prepared.IntegrationId, prepared.AccessToken,
                    (token, ct) => _adapter.InsertEventAsync(token, calendarId, eventPayload, ct),
                    now, cancellationToken)
                .ConfigureAwait(false);

            googleEventId = call.Outcome is PractitionerGoogleCallOutcome.Succeeded ? call.Value : null;
            error = call.Failure?.Message;
        }

        var recordedCalendarId = prepared.UsesAppCalendar ? target.CalendarId : null;

        await _complete
            .HandleAsync(
                new CompletePractitionerCalendarSyncCommand(null, prepared.IntegrationId, payload.SlotId.Value, googleEventId, error, recordedCalendarId),
                cancellationToken)
            .ConfigureAwait(false);

        if (googleEventId is not null)
            await _events
                .PublishAsync(new PractitionerCalendarSyncCompleted(actorId, prepared.IntegrationId, SessionsPushed: 1, BusyBlocksDetected: 0, ConflictsDetected: 0, now), cancellationToken)
                .ConfigureAwait(false);
        else
            await _events
                .PublishAsync(new PractitionerCalendarSyncFailed(actorId, prepared.IntegrationId, error ?? "unknown_error", now), cancellationToken)
                .ConfigureAwait(false);
    }

    private sealed record ScheduleCreatedPayload(
        GuidValue? TenantId, GuidValue? SlotId, string? Title, DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, string? Location, OwnerValue? Owner);

    private sealed record OwnerValue(int Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}

public sealed class ClassCancelledPractitionerCalendarSyncHandler : IOutboxEventHandler
{

    private readonly PreparePractitionerCalendarDeleteHandler _prepare;
    private readonly CompletePractitionerCalendarDeleteHandler _complete;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly PractitionerGoogleCalendarCall _calls;
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly IPractitionerCalendarSyncEventPublisher _events;

    public ClassCancelledPractitionerCalendarSyncHandler(
        PreparePractitionerCalendarDeleteHandler prepare,
        CompletePractitionerCalendarDeleteHandler complete,
        IGoogleCalendarAdapter adapter,
        PractitionerGoogleCalendarCall calls,
        IPractitionerIntegrationRepository integrations,
        IPractitionerCalendarSyncEventPublisher events)
    {
        _prepare = prepare;
        _complete = complete;
        _adapter = adapter;
        _calls = calls;
        _integrations = integrations;
        _events = events;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClassCancelledPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        // G3 (#10257) — a venue-less slot's record carries a null tenant (see PractitionerCalendarSyncRecord),
        // so the delete is keyed by (null tenant, SessionId) and finds it; a slot with nothing synced finds nothing.
        TenantId? tenantId = payload.TenantId is { } tenant ? new TenantId(tenant.Value) : null;

        // Prepare resolves (and, when no Google event was ever created, fully finishes) the deletion by
        // (TenantId, SessionId) alone — see PreparePractitionerCalendarDeleteHandler's own remarks.
        var prepared = await _prepare
            .HandleAsync(new PreparePractitionerCalendarDeleteCommand(tenantId, payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        if (prepared is null)
            return;

        var now = DateTimeOffset.UtcNow;

        // #4570 — same one-refresh-one-retry as the insert path above.
        var call = await _calls
            .ExecuteAsync(
                prepared.IntegrationId, prepared.AccessToken,
                (token, ct) => _adapter.DeleteEventAsync(token, prepared.GoogleCalendarId ?? PractitionerFlowOsCalendar.PrimaryCalendarId, prepared.GoogleEventId, ct),
                now, cancellationToken)
            .ConfigureAwait(false);

        var success = call.Outcome is PractitionerGoogleCallOutcome.Succeeded;
        var error = call.Failure?.Message;

        await _complete
            .HandleAsync(new CompletePractitionerCalendarDeleteCommand(tenantId, payload.SlotId.Value, success, error), cancellationToken)
            .ConfigureAwait(false);

        // ClassCancelled carries no actor id (see the payload record below), so it must be resolved from
        // the integration this delete targeted — same lookup PreparePractitionerCalendarDeleteHandler
        // already does internally, just re-read here since it never hands the actor back to this caller.
        var integration = await _integrations.FindByIdAsync(prepared.IntegrationId, cancellationToken).ConfigureAwait(false);
        if (integration is null)
            return;

        if (success)
            await _events
                .PublishAsync(
                    new PractitionerCalendarSyncCompleted(integration.ActorId, prepared.IntegrationId, SessionsPushed: 1, BusyBlocksDetected: 0, ConflictsDetected: 0, now),
                    cancellationToken)
                .ConfigureAwait(false);
        else
            await _events
                .PublishAsync(
                    new PractitionerCalendarSyncFailed(integration.ActorId, prepared.IntegrationId, error ?? "unknown_error", now),
                    cancellationToken)
                .ConfigureAwait(false);
    }

    private sealed record ClassCancelledPayload(GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset CancelledAtUtc, string? ReasonCode);

    private sealed record GuidValue(Guid Value);
}
