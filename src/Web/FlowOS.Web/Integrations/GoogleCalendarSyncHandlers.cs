// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.Commands;

namespace FlowOS.Web.Integrations;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4412) — the last of the four inputs this task composes
// (#4408 TenantCalendarSyncRecord, #4409 ScheduleCreated's Start/End/Location, #4410
// IGoogleCalendarAdapter, #4411 activation). Both handlers are thin: all logic lives in
// SyncSessionToCalendarCommand/RemoveSessionFromCalendarCommand, which the domain event's own payload
// (deserialized here) is translated into. Neither handler may throw back into the outbox drain in a way
// that matters — the command handlers themselves already never throw (see their own remarks); a payload
// this handler cannot even READ is the one case that still throws, per every sibling outbox handler's
// convention (a missing/renamed field must not silently no-op forever).

public sealed class ScheduleCreatedGoogleCalendarSyncHandler : IOutboxEventHandler
{
    private readonly SyncSessionToCalendarHandler _sync;

    public ScheduleCreatedGoogleCalendarSyncHandler(SyncSessionToCalendarHandler sync) => _sync = sync;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ScheduleCreatedPayload>(message.Payload);

        if (payload?.SlotId is null || string.IsNullOrWhiteSpace(payload.Title)
            || payload.StartUtc is null || payload.EndUtc is null)
        {
            throw new InvalidOperationException("outbox.schedule_created_unreadable");
        }

        // #4952/DEC-109 — a venue-less slot belongs to no tenant, so there is no studio's connected
        // Google Calendar to sync it to. A null TenantId here is that legitimate case, not unreadable
        // data.
        if (payload.TenantId is null)
            return;

        await _sync.HandleAsync(
            new SyncSessionToCalendarCommand(
                new TenantId(payload.TenantId.Value),
                payload.SlotId.Value,
                payload.Title,
                payload.StartUtc.Value,
                payload.EndUtc.Value,
                string.IsNullOrWhiteSpace(payload.Location) ? "Online" : payload.Location),
            cancellationToken).ConfigureAwait(false);
    }

    // Matches ScheduleCreated's actual field set (#4409) — TenantId/SlotId deserialize as the wrapped
    // Guid records EF's JSON serialization produces for a value-object record struct.
    private sealed record ScheduleCreatedPayload(
        GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset OccurredAtUtc, int Capacity, string? Title,
        DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, string? Location);

    private sealed record GuidValue(Guid Value);
}

public sealed class ClassCancelledGoogleCalendarSyncHandler : IOutboxEventHandler
{
    private readonly RemoveSessionFromCalendarHandler _remove;

    public ClassCancelledGoogleCalendarSyncHandler(RemoveSessionFromCalendarHandler remove) => _remove = remove;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClassCancelledPayload>(message.Payload);

        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        // #4952/DEC-109 — see ScheduleCreatedGoogleCalendarSyncHandler: a venue-less slot was never
        // synced to a calendar in the first place, so there is nothing to remove.
        if (payload.TenantId is null)
            return;

        await _remove.HandleAsync(
            new RemoveSessionFromCalendarCommand(new TenantId(payload.TenantId.Value), payload.SlotId.Value),
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record ClassCancelledPayload(GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset CancelledAtUtc, string? ReasonCode);

    private sealed record GuidValue(Guid Value);
}

// #4438 — the follow-up #4412 was explicitly scoped out: ScheduleSlot.UpdateTimeRange/UpdateDetails raised
// no domain event, so an edited (rescheduled or relocated) session went stale on the studio's connected
// calendar. ScheduleUpdated now carries the same full snapshot ScheduleCreated does, and this consumer
// pushes it as a full-resource PUT (events.update) against the session's existing GoogleEventId, never an
// insert — UpdateSessionCalendarEventHandler is itself a no-op when no synced record exists (never synced
// in the first place, or the session's calendar event was since removed).
public sealed class ScheduleUpdatedGoogleCalendarSyncHandler : IOutboxEventHandler
{
    private readonly UpdateSessionCalendarEventHandler _update;

    public ScheduleUpdatedGoogleCalendarSyncHandler(UpdateSessionCalendarEventHandler update) => _update = update;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleUpdated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ScheduleUpdatedPayload>(message.Payload);

        if (payload?.SlotId is null || string.IsNullOrWhiteSpace(payload.Title)
            || payload.StartUtc is null || payload.EndUtc is null)
        {
            throw new InvalidOperationException("outbox.schedule_updated_unreadable");
        }

        // #4952/DEC-109 — see ScheduleCreatedGoogleCalendarSyncHandler: a venue-less slot has nothing
        // synced to update.
        if (payload.TenantId is null)
            return;

        await _update.HandleAsync(
            new UpdateSessionCalendarEventCommand(
                new TenantId(payload.TenantId.Value),
                payload.SlotId.Value,
                payload.Title,
                payload.StartUtc.Value,
                payload.EndUtc.Value,
                string.IsNullOrWhiteSpace(payload.Location) ? "Online" : payload.Location),
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record ScheduleUpdatedPayload(
        GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset OccurredAtUtc, string? Title,
        DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, string? Location);

    private sealed record GuidValue(Guid Value);
}
