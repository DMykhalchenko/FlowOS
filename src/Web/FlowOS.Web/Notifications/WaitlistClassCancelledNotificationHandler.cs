// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #7786 (D50-S2, DEC-356 item 2) — a class cancelled by its leader or the space closes its queue (<see cref="WaitlistEntry.CloseBecauseClassCancelled"/>, raised as
/// <see cref="WaitlistEntryRemoved"/> with the reason <see cref="BookingCancellationReasons.ClassCancelled"/>), and each person who was waiting, or was offered the seat and had not
/// answered, is told <b>quietly, in the app only</b>: no push, no Telegram, no letter. The booked get the loud notice and the mandatory sheet from the booking side; this is the queue's half.
/// </summary>
/// <remarks>
/// One event, one row per entry: the correlation key is the entry, so a redelivery collides with the row the first attempt wrote and is refused by the database. A person who left the queue
/// themselves (another reason) is never told, and a client with no account has no inbox to read an in-app row in, so nothing is requested for them.
/// </remarks>
internal sealed class WaitlistClassCancelledNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.waitlist_class_cancelled";

    private readonly RequestNotificationHandler _requestNotification;
    private readonly IScheduleSlotRepository _slots;
    private readonly IClientRepository _clients;
    private readonly StudioTime _studioTime;
    private readonly ILogger<WaitlistClassCancelledNotificationHandler> _logger;

    public WaitlistClassCancelledNotificationHandler(
        RequestNotificationHandler requestNotification,
        IScheduleSlotRepository slots,
        IClientRepository clients,
        StudioTime studioTime,
        ILogger<WaitlistClassCancelledNotificationHandler> logger)
    {
        _requestNotification = requestNotification;
        _slots = slots;
        _clients = clients;
        _studioTime = studioTime;
        _logger = logger;
    }

    public string EventType => typeof(WaitlistEntryRemoved).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var removed = JsonSerializer.Deserialize<WaitlistEntryRemovedPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        if (removed.ReasonCode != BookingCancellationReasons.ClassCancelled)
            return;

        var tenant = new TenantId(removed.TenantId.Value);
        var subject = new BookingSubject(removed.SubjectKind, removed.ClientId.Value);

        string recipient;
        if (subject.Kind == BookingSubjectKind.PlatformActor)
        {
            recipient = RecipientRef.ForActor(subject.Id).ToString();
        }
        else
        {
            var client = await _clients.FindAsync(new CrmClientId(subject.Id), tenant, cancellationToken).ConfigureAwait(false);
            if (client?.LinkedActorId is null)
                return;

            recipient = RecipientRef.ForClient(subject.Id).ToString();
        }

        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(removed.SlotId.Value) };
        var slot = await _slots.FindAsync(new ScheduleSlotId(removed.SlotId.Value), tenant, cancellationToken).ConfigureAwait(false);
        if (slot is not null)
        {
            parameters["ClassName"] = slot.Title;
            parameters["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of());
            ConfidentialClassNotice.Neutralise(slot, parameters);
        }

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenant, NotificationChannel.InApp, TemplateKey, recipient, removed.EntryId.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the person has the row.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }

    private sealed record WaitlistEntryRemovedPayload(GuidValue TenantId, GuidValue EntryId, GuidValue ClientId, GuidValue SlotId, string ReasonCode, BookingSubjectKind SubjectKind = BookingSubjectKind.Client);

    private sealed record GuidValue(Guid Value);
}
