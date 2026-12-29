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
/// #7902 / DEC-236 — an in-person class was moved online (<c>ClassMovedOnline</c>, raised by <c>ScheduleSlot.MoveOnline</c> as part of cancelling a
/// hall rental): every person who HOLDS a seat that was booked before the move is told, once. Nothing that reaches people consumed
/// <c>ScheduleUpdated</c>, so without this a student found out from an empty hall.
/// </summary>
/// <remarks>
/// The notice says the class is online, that the way in shows on the class page from the join window, and that the person may leave before it
/// starts. It names no link (INV-SCH-012) and it promises NO refund: a booking paid by a membership has no money to return, and the consumer
/// that restores its visit does not exist yet — the refund of a paid one happens on the cancel path (#7385), not in this wording.
/// Addressed like <see cref="BookingParticipantCancellationNotificationHandler"/>: a CRM client through its client reference, a person with no
/// studio record directly, over the channels they can be reached on. One notification per booking and channel, so a redelivery is refused as a
/// duplicate by Notifications' own dedup and is not an error; a booking made after the move knew what it was and is not told.
/// </remarks>
internal sealed class ClassMovedOnlineNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.class_moved_online";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly IClientRepository _clients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly HostPushRequester _push;
    private readonly ILogger<ClassMovedOnlineNotificationHandler> _logger;
    private readonly Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? _users;
    private readonly FamilyAddressee? _family;

    public ClassMovedOnlineNotificationHandler(
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        IClientRepository clients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        HostPushRequester push,
        ILogger<ClassMovedOnlineNotificationHandler> logger,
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

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassMovedOnline).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var moved = JsonSerializer.Deserialize<ClassMovedOnlinePayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        // A class that was in a hall has a venue, so a tenant; with none there is no booking this module could have told.
        if (moved.TenantId is not { } tenantValue)
            return;

        var tenant = new TenantId(tenantValue.Value);
        var slot = await _slots.FindAsync(new ScheduleSlotId(moved.SlotId.Value), tenant, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return;

        var bookings = await _bookings.GetBySlotAsync(tenant, new BookingSlotId(moved.SlotId.Value), cancellationToken).ConfigureAwait(false);
        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
            ["ClassName"] = slot.Title,
            ["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
        };
        ConfidentialClassNotice.Neutralise(slot, parameters);

        foreach (var booking in bookings.Where(b => b.Status == BookingStatus.Confirmed && b.RequestedAtUtc < moved.MovedOnlineAtUtc))
            await TellAsync(booking, tenant, slot.ScheduledRange.StartUtc, parameters, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task TellAsync(
        BookingAggregate booking, TenantId tenant, DateTimeOffset classStartsAt, IReadOnlyDictionary<string, string> parameters, OutboxMessage message, CancellationToken cancellationToken)
    {
        string recipient;
        IReadOnlyList<NotificationChannel> channels;
        PlatformActorId? person = null;
        if (booking.SubjectKind == BookingSubjectKind.Client)
        {
            var client = await _clients.FindAsync(new CrmClientId(booking.SubjectId), tenant, cancellationToken).ConfigureAwait(false);
            Guid? told = null;
            if (_family is not null)
            {
                var family = await _family.ForAsync(tenant, client, booking.MembershipId, cancellationToken).ConfigureAwait(false);
                (client, parameters) = (family.Client, ChildClassName.Add(parameters, family.ChildName));
                told = family.ChildName is null ? null : family.Client!.Id.Value;
            }
            person = client?.LinkedActorId;
            recipient = RecipientRef.ForClient(told ?? booking.SubjectId).ToString();
            channels = client?.LinkedActorId is { } linked
                ? await _reachability.FilterAsync(Channels, tenant, linked, cancellationToken).ConfigureAwait(false)
                : [NotificationChannel.Email];
            channels = await ClientEmailAddress.RequestableAsync(client, channels, _users, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            person = new PlatformActorId(booking.SubjectId);
            recipient = RecipientRef.ForActor(booking.SubjectId).ToString();
            channels = await _reachability.FilterAsync(Channels, TenantId.Platform, new PlatformActorId(booking.SubjectId), cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenant, channel, TemplateKey, recipient, booking.Id.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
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
                    TemplateKey, channel, message.Id, ex.Message);
            }
        }

        // D52-X25 — the student is pushed too when they have a device: «Термін» within 24 h of the class, «Інфо» later.
        if (person is { } actor)
            await _push.RequestAsync(
                tenant, TemplateKey, EventRelation.Attends, actor, booking.Id.Value.ToString(), HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, classStartsAt, cancellationToken)
                .ConfigureAwait(false);
    }

    private sealed record ClassMovedOnlinePayload(GuidValue? TenantId, GuidValue SlotId, DateTimeOffset MovedOnlineAtUtc);

    private sealed record GuidValue(Guid Value);
}
