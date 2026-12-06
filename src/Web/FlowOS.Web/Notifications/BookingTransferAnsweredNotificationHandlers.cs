// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// D52-X69 item 5 (#12188) — the space that proposed to move a person is told once when the person kept the booking as it was or did not answer. A withdrawal is the host's own act and
/// tells nobody, as with an invitation. The recipient is the host who proposed, a person, so the notice is addressed under the platform tenant with an in-app channel only; the correlation key is
/// the proposal (the held seat in the new class), so a redelivery collides with the row the first attempt wrote and is refused as a duplicate. The class named is the NEW one, the one proposed.
/// </summary>
internal abstract class BookingTransferAnsweredNotification<TEvent> : IOutboxEventHandler
{
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IStudentProfileRepository _students;
    private readonly IScheduleSlotRepository _slots;
    private readonly StudioTime _studioTime;
    private readonly ILogger _logger;

    protected BookingTransferAnsweredNotification(
        RequestNotificationHandler requestNotification, IStudentProfileRepository students, IScheduleSlotRepository slots, StudioTime studioTime, ILogger logger)
    {
        _requestNotification = requestNotification;
        _students = students;
        _slots = slots;
        _studioTime = studioTime;
        _logger = logger;
    }

    // Declared by each handler as a literal typeof(...): the architecture censuses read the event a handler consumes from its source.
    public abstract string EventType { get; }

    protected abstract string TemplateKey { get; }

    protected abstract (Guid Proposal, Guid Slot, Guid Person, Guid Host) Facts(TEvent domainEvent);

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var domainEvent = JsonSerializer.Deserialize<TEvent>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        var (proposal, slotId, person, host) = Facts(domainEvent);

        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        var profile = await _students.FindByActorAsync(new PlatformActorId(person), cancellationToken).ConfigureAwait(false);

        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = $"/me/event/{slotId}" };
        if (ActionItemsClient.ShortName(FirstWord(profile?.DisplayName), LastWord(profile?.DisplayName)) is { } name)
            parameters["Name"] = name;
        if (slot is not null)
        {
            parameters["ClassName"] = slot.Title;
            parameters["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("ddd, HH:mm", NotificationCulture.Of());
        }

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(host).ToString(), proposal.ToString(), parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the host has the row.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }

    private static string? FirstWord(string? name) => name?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    private static string? LastWord(string? name)
    {
        var parts = name?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        return parts.Length > 1 ? parts[^1] : null;
    }
}

internal sealed class BookingTransferDeclinedNotificationHandler(
    RequestNotificationHandler requestNotification, IStudentProfileRepository students, IScheduleSlotRepository slots, StudioTime studioTime,
    ILogger<BookingTransferDeclinedNotificationHandler> logger)
    : BookingTransferAnsweredNotification<BookingTransferDeclined>(requestNotification, students, slots, studioTime, logger)
{
    public const string Key = "booking.transfer_declined";

    public override string EventType => typeof(BookingTransferDeclined).FullName!;

    protected override string TemplateKey => Key;

    protected override (Guid Proposal, Guid Slot, Guid Person, Guid Host) Facts(BookingTransferDeclined e) =>
        (e.BookingId.Value, e.SlotId.Value, e.AnswerActorId.Value, e.HostActorId.Value);
}

internal sealed class BookingTransferExpiredNotificationHandler(
    RequestNotificationHandler requestNotification, IStudentProfileRepository students, IScheduleSlotRepository slots, StudioTime studioTime,
    ILogger<BookingTransferExpiredNotificationHandler> logger)
    : BookingTransferAnsweredNotification<BookingTransferExpired>(requestNotification, students, slots, studioTime, logger)
{
    public const string Key = "booking.transfer_expired";

    public override string EventType => typeof(BookingTransferExpired).FullName!;

    protected override string TemplateKey => Key;

    protected override (Guid Proposal, Guid Slot, Guid Person, Guid Host) Facts(BookingTransferExpired e) =>
        (e.BookingId.Value, e.SlotId.Value, e.AnswerActorId.Value, e.HostActorId.Value);
}
