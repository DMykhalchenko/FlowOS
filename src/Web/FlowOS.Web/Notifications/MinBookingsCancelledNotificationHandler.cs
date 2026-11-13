// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Notifications;

// D52-B1 / #10300 — «Заняття скасовано: записів 2 з 3». The teacher and the space are told that a class was cancelled BY THE RULE, with the numbers the event carries
// (the bookings are cancelled by this same event, so a count taken here would read 0). Only that reason: a class cancelled by hand needs no notice to the person who
// did it. Email only for now — the Telegram twin needs the messenger catalogue's approved template first (the catalogue is provisioned ahead of the transport, #3680).
//
// WHO: the person the class's bookings are reported to (BookingHostRecipientResolver: the linked teacher, else the space's host) AND the practitioner who owns the
// class when that is someone else; a class with no studio has only its owner. Duplicates collapse — one person is told once.
public sealed class MinBookingsCancelledNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "class.cancelled_min_bookings";

    private readonly BookingHostRecipientResolver _recipients;
    private readonly ITenantHostResolver _hosts;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IScheduleSlotRepository _slots;
    private readonly ILogger<MinBookingsCancelledNotificationHandler> _logger;

    public MinBookingsCancelledNotificationHandler(
        BookingHostRecipientResolver recipients,
        ITenantHostResolver hosts,
        RequestNotificationHandler requestNotification,
        IScheduleSlotRepository slots,
        ILogger<MinBookingsCancelledNotificationHandler> logger)
    {
        _recipients = recipients;
        _hosts = hosts;
        _requestNotification = requestNotification;
        _slots = slots;
        _logger = logger;
    }

    public string EventType => typeof(ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var cancelled = JsonSerializer.Deserialize<ClassCancelled>(message.Payload)
            ?? throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        if (cancelled.ReasonCode != ScheduleSlot.MinBookingsCancelReason || cancelled.BookedCount is not { } booked || cancelled.MinBookings is not { } min)
            return;

        var slot = cancelled.TenantId is { } tenant
            ? await _slots.FindAsync(cancelled.SlotId, tenant, cancellationToken).ConfigureAwait(false)
            : await _slots.FindByIdAsync(cancelled.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
        {
            _logger.LogWarning("MinBookings notice: class {SlotId} is gone; nobody to tell.", cancelled.SlotId.Value);
            return;
        }

        var actors = new List<PlatformActorId>();
        if (cancelled.TenantId is { } studio)
        {
            if (await _recipients.ResolveAsync(studio, cancelled.SlotId, cancellationToken).ConfigureAwait(false) is { } resolved)
                actors.Add(resolved.ActorId);
            if (await _hosts.ResolveHostActorAsync(studio, cancellationToken).ConfigureAwait(false) is { } host)
                actors.Add(host);
        }

        if (slot.Owner.Kind == SlotOwnerKind.Practitioner)
            actors.Add(new PlatformActorId(slot.Owner.Id));

        var parameters = new Dictionary<string, string>
        {
            ["ClassName"] = slot.Title,
            ["Booked"] = booked.ToString(CultureInfo.InvariantCulture),
            ["Min"] = min.ToString(CultureInfo.InvariantCulture),
        };

        foreach (var actor in actors.Distinct())
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        cancelled.TenantId,
                        NotificationChannel.Email,
                        TemplateKey,
                        RecipientRef.ForActor(actor.Value).ToString(),
                        cancelled.SlotId.Value.ToString(),
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notice for class {SlotId}: {Code}. Not retried — a rejection does not become acceptance.",
                    TemplateKey, cancelled.SlotId.Value, ex.Message);
            }
        }
    }
}
