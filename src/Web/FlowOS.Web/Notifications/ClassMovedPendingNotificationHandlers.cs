// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #7347 / DEC-385 — the people who hold a seat in a class that was moved after an alarm are told twice: that it was moved and its time is to be agreed (their
/// booking and payment are kept), and, once the host chose the new time, what it is. Neither promises a refund: the person may leave the class on the ordinary path.
/// </summary>
/// <remarks>
/// Addressed like <see cref="ClassMovedOnlineNotificationHandler"/>: a CRM client through its client reference, a person with no studio record directly, over the
/// channels they can be reached on (in the app and by e-mail, as <see cref="ClassTermsChangedNotificationHandler"/>; Telegram follows through the platform binding).
/// A class with no studio has no tenant: its bookings are read across tenants by slot, every one is a person's own, and the request carries no tenant (DEC-366).
/// The correlation key carries the moment of the event, so a class moved twice tells its people twice, while a redelivery of one event collides with its own row and
/// is refused as a duplicate by Notifications' dedup — not an error.
/// </remarks>
internal sealed class ClassMoveBookedNotifier
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.InApp, NotificationChannel.Email];

    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly IClientRepository _clients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly HostPushRequester _push;
    private readonly ILogger<ClassMoveBookedNotifier> _logger;
    private readonly Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? _users;
    private readonly FamilyAddressee? _family;

    public ClassMoveBookedNotifier(
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        IClientRepository clients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        HostPushRequester push,
        ILogger<ClassMoveBookedNotifier> logger,
        Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? users = null,
        FamilyAddressee? family = null)
    {
        _family = family;
        _bookings = bookings;
        _slots = slots;
        _clients = clients;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _studioTime = studioTime;
        _push = push;
        _logger = logger;
        _users = users;
    }

    // `at` is the time the notice names (the time it was moved from, or the new one); `bookedBefore` keeps out a booking that was made after the event and knew.
    public async Task TellAsync(
        string templateKey, TenantId? tenant, ScheduleSlotId slotId, DateTimeOffset at, DateTimeOffset occurredAtUtc, DateTimeOffset? bookedBefore,
        OutboxMessage message, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return;

        var bookedSlot = new BookingSlotId(slotId.Value);
        var bookings = tenant is { } studio
            ? await _bookings.GetBySlotAsync(studio, bookedSlot, cancellationToken).ConfigureAwait(false)
            : await _bookings.GetBySlotIdsAsync([bookedSlot], cancellationToken).ConfigureAwait(false);

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
            ["ClassName"] = slot.Title,
            ["When"] = _studioTime.ToDisplay(at).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
        };
        ConfidentialClassNotice.Neutralise(slot, parameters);

        foreach (var booking in bookings.Where(b => b.Status == BookingStatus.Confirmed && (bookedBefore is null || b.RequestedAtUtc < bookedBefore)))
            await TellOneAsync(booking, tenant, templateKey, occurredAtUtc, at, parameters, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task TellOneAsync(
        BookingAggregate booking, TenantId? tenant, string templateKey, DateTimeOffset occurredAtUtc, DateTimeOffset classStartsAt, IReadOnlyDictionary<string, string> parameters,
        OutboxMessage message, CancellationToken cancellationToken)
    {
        string recipient;
        IReadOnlyList<NotificationChannel> channels;
        PlatformActorId? person = null;
        if (booking.SubjectKind == BookingSubjectKind.Client && tenant is { } studio)
        {
            var client = await _clients.FindAsync(new CrmClientId(booking.SubjectId), studio, cancellationToken).ConfigureAwait(false);
            Guid? told = null;
            if (_family is not null)
            {
                var family = await _family.ForAsync(studio, client, booking.MembershipId, cancellationToken).ConfigureAwait(false);
                (client, parameters) = (family.Client, ChildClassName.Add(parameters, family.ChildName));
                told = family.ChildName is null ? null : family.Client!.Id.Value;
            }
            person = client?.LinkedActorId;
            recipient = RecipientRef.ForClient(told ?? booking.SubjectId).ToString();
            channels = client?.LinkedActorId is { } linked
                ? await _reachability.FilterAsync(Channels, studio, linked, cancellationToken).ConfigureAwait(false)
                : [NotificationChannel.Email];
            channels = await ClientEmailAddress.RequestableAsync(client, channels, _users, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            recipient = RecipientRef.ForActor(booking.SubjectId).ToString();
            person = new PlatformActorId(booking.SubjectId);
            channels = await _reachability.FilterAsync(Channels, TenantId.Platform, new PlatformActorId(booking.SubjectId), cancellationToken)
                .ConfigureAwait(false);
        }

        var correlationKey = $"{booking.Id.Value}:{occurredAtUtc.UtcTicks}";
        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(tenant, channel, templateKey, recipient, correlationKey, parameters, IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery: a replay collides with the row the first attempt wrote and is refused by the database.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification on channel {Channel} for outbox message {OutboxId}: {Code}. Not retried.",
                    templateKey, channel, message.Id, ex.Message);
            }
        }

        // D52-X25 — a student told the class they booked changed is pushed too, when they have a device: «Термін» within 24 h of the class, «Інфо» later.
        if (person is { } actor)
            await _push.RequestAsync(
                tenant, templateKey, EventRelation.Attends, actor, correlationKey, HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, classStartsAt, cancellationToken)
                .ConfigureAwait(false);
    }
}

// «Перенесено, час уточнюється»: the time named is the one the class had.
internal sealed class ClassMovedPendingNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.class_moved_pending";

    private readonly ClassMoveBookedNotifier _notifier;

    public ClassMovedPendingNotificationHandler(ClassMoveBookedNotifier notifier) => _notifier = notifier;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassMovedPending).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var moved = JsonSerializer.Deserialize<ClassMovedPendingPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        await _notifier.TellAsync(
                TemplateKey, moved.TenantId is { } t ? new TenantId(t.Value) : null, new ScheduleSlotId(moved.SlotId.Value), moved.WasStartUtc, moved.MovedAtUtc,
                bookedBefore: moved.MovedAtUtc, message, cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record ClassMovedPendingPayload(GuidValue? TenantId, GuidValue SlotId, DateTimeOffset MovedAtUtc, DateTimeOffset WasStartUtc);

    private sealed record GuidValue(Guid Value);
}

// «Новий час»: the time named is the new one, and everyone who still holds a seat is told.
internal sealed class ClassNewTimeChosenNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.class_new_time";

    private readonly ClassMoveBookedNotifier _notifier;

    public ClassNewTimeChosenNotificationHandler(ClassMoveBookedNotifier notifier) => _notifier = notifier;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassNewTimeChosen).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var chosen = JsonSerializer.Deserialize<ClassNewTimeChosenPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        await _notifier.TellAsync(
                TemplateKey, chosen.TenantId is { } t ? new TenantId(t.Value) : null, new ScheduleSlotId(chosen.SlotId.Value), chosen.NewStartUtc, chosen.ChosenAtUtc,
                bookedBefore: null, message, cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record ClassNewTimeChosenPayload(GuidValue? TenantId, GuidValue SlotId, DateTimeOffset ChosenAtUtc, DateTimeOffset NewStartUtc);

    private sealed record GuidValue(Guid Value);
}
