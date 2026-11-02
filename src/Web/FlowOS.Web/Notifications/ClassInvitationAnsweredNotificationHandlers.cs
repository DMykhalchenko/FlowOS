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
/// DEC-394 (#9279, board InboxInviteDeclined) — the TEACHER's «Події»: «Марія Б. відхилила запрошення» and «Марія Б. не відповіла», two quiet rows, no alarm and no reason asked. The
/// recipient is the teacher, a person, so the notice is addressed under the platform tenant with an in-app channel only; the correlation key is the booking, so a redelivery collides
/// with the row the first attempt wrote and is refused as a duplicate. A withdrawal is the teacher's own act and tells nobody.
/// </summary>
internal abstract class ClassInvitationAnsweredNotification<TEvent> : IOutboxEventHandler
{
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IStudentProfileRepository _students;
    private readonly IScheduleSlotRepository _slots;
    private readonly StudioTime _studioTime;
    private readonly ILogger _logger;

    protected ClassInvitationAnsweredNotification(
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

    protected abstract (Guid Booking, Guid Slot, Guid Student, Guid Teacher) Facts(TEvent domainEvent);

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var domainEvent = JsonSerializer.Deserialize<TEvent>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        var (booking, slotId, student, teacher) = Facts(domainEvent);

        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        var profile = await _students.FindByActorAsync(new PlatformActorId(student), cancellationToken).ConfigureAwait(false);

        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = $"/practitioner/students/{student}" };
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
                    TenantId.Platform, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(teacher).ToString(), booking.ToString(), parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the teacher has the row.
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

internal sealed class BookingInvitationDeclinedNotificationHandler(
    RequestNotificationHandler requestNotification, IStudentProfileRepository students, IScheduleSlotRepository slots, StudioTime studioTime,
    ILogger<BookingInvitationDeclinedNotificationHandler> logger)
    : ClassInvitationAnsweredNotification<BookingInvitationDeclined>(requestNotification, students, slots, studioTime, logger)
{
    public const string Key = "booking.invitation_declined";

    public override string EventType => typeof(BookingInvitationDeclined).FullName!;

    protected override string TemplateKey => Key;

    protected override (Guid Booking, Guid Slot, Guid Student, Guid Teacher) Facts(BookingInvitationDeclined e) =>
        (e.BookingId.Value, e.SlotId.Value, e.StudentActorId.Value, e.TeacherActorId.Value);
}

internal sealed class BookingInvitationExpiredNotificationHandler(
    RequestNotificationHandler requestNotification, IStudentProfileRepository students, IScheduleSlotRepository slots, StudioTime studioTime,
    ILogger<BookingInvitationExpiredNotificationHandler> logger)
    : ClassInvitationAnsweredNotification<BookingInvitationExpired>(requestNotification, students, slots, studioTime, logger)
{
    public const string Key = "booking.invitation_expired";

    public override string EventType => typeof(BookingInvitationExpired).FullName!;

    protected override string TemplateKey => Key;

    protected override (Guid Booking, Guid Slot, Guid Student, Guid Teacher) Facts(BookingInvitationExpired e) =>
        (e.BookingId.Value, e.SlotId.Value, e.StudentActorId.Value, e.TeacherActorId.Value);
}
