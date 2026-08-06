using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Notifications;

// #3645 — the studio side of BookingCreated. BookingConfirmedNotificationHandler tells the CLIENT; this
// handler tells the HOST/instructor, which until now nobody did — the studio found out only by opening the
// admin list (pull, not push).
//
// Domain decision (recorded, not left implicit): the instructor is resolved by a QUERY at handler time,
// not by extending BookingCreated's payload. Booking must not reference Scheduling (AGENTS.md), and the
// event is raised by the Booking aggregate, which has no way to know an instructor id at creation time
// without that reference. SlotId — already on the event — is the only join key this handler needs, and the
// Web layer is the sanctioned place for two modules to meet at handler time (ADR-0015 / #1904, same
// reasoning BookingConfirmedNotificationHandler's own header already gives).
//
// Recipient resolution, in order:
//   1. The slot's assigned instructor (ScheduleSlot.InstructorId), if any, resolved to their LINKED actor
//      (StudioInstructor.LinkedActorId — set only once the practitioner accepts the studio's collaboration,
//      DEC-032). An instructor who hasn't linked yet has no notifiable identity.
//   2. Otherwise (no instructor assigned, or assigned but not yet linked): the tenant's Host-role account,
//      via ITenantHostResolver — the same "who represents the studio when there's no named human" fallback
//      #3142 already built, applied here for the same reason.
//   3. If neither resolves to anybody (a studio with zero Host accounts), there is nobody to notify — logged,
//      not thrown: an empty studio configuration is not a bug in this event's handling.
public sealed class BookingHostNotifiedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.host_notified";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly ITenantHostResolver _hostResolver;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<BookingHostNotifiedNotificationHandler> _logger;

    public BookingHostNotifiedNotificationHandler(
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<BookingHostNotifiedNotificationHandler> logger)
    {
        _slots = slots;
        _instructors = instructors;
        _hostResolver = hostResolver;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => "FlowOS.Modules.Booking.Domain.Events.BookingCreated";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCreatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_created_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);

        var actorId = await ResolveHostActorAsync(tenantId, new ScheduleSlotId(payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        if (actorId is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for booking {BookingId} on tenant {TenantId} — studio has no linked " +
                "instructor and no Host-role account. Not retried.",
                payload.BookingId.Value, tenantId.Value);
            return;
        }

        var recipient = RecipientRef.ForActor(actorId.Value.Value).ToString();

        // Same idempotency/rejection shape as BookingConfirmedNotificationHandler: delivery is at-least-once,
        // a replay collides with the row the first attempt wrote (unique on tenant/recipient/correlation/
        // channel/template) and is refused by the database rather than raced here; any other domain rejection
        // is permanent for this event on this channel and must not be retried forever.
        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        channel,
                        TemplateKey,
                        recipient,
                        payload.BookingId.Value.ToString()),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the booking.host_notified notification on channel {Channel} for outbox message {OutboxId}: {Code}. " +
                    "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }
    }

    private async Task<PlatformActorId?> ResolveHostActorAsync(
        TenantId tenantId, ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(slotId, tenantId, cancellationToken).ConfigureAwait(false);
        if (slot?.InstructorId is { } instructorId)
        {
            var instructor = await _instructors.FindAsync(instructorId, tenantId, cancellationToken).ConfigureAwait(false);
            if (instructor?.LinkedActorId is { } linkedActorId)
                return linkedActorId;
        }

        return await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCreatedPayload(
        GuidValue TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
