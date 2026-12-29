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
/// #7427 / DEC-255 D21-S5 — the leader of a class changed (<c>SlotLeaderReplaced</c>, raised by <c>ScheduleSlot.ReplaceLeader</c>): every person who HOLDS a seat that was
/// booked before the change is told once «Веде X · замість Y» and that they may leave before the class starts (the free-cancel reason of the family «заняття змінено хостом»).
/// </summary>
/// <remarks>
/// Addressed like <see cref="ClassMovedOnlineNotificationHandler"/>: a CRM client through its client reference, a person with no studio record directly, over the channels
/// they can be reached on, one notification per booking and channel so a redelivery is refused as a duplicate. A booking made after the change knew who leads and is not told.
/// The names are the roster's display names; a leader whose roster entry is gone is left out of the line rather than guessed.
/// </remarks>
internal sealed class SlotLeaderReplacedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.leader_replaced";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IClientRepository _clients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly HostPushRequester _push;
    private readonly ILogger<SlotLeaderReplacedNotificationHandler> _logger;
    private readonly Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? _users;
    private readonly FamilyAddressee? _family;

    public SlotLeaderReplacedNotificationHandler(
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        IClientRepository clients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        HostPushRequester push,
        ILogger<SlotLeaderReplacedNotificationHandler> logger,
        Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? users = null,
        FamilyAddressee? family = null)
    {
        _family = family;
        _bookings = bookings;
        _slots = slots;
        _instructors = instructors;
        _clients = clients;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _studioTime = studioTime;
        _push = push;
        _logger = logger;
        _users = users;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.SlotLeaderReplaced).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var replaced = JsonSerializer.Deserialize<SlotLeaderReplacedPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        // A class with no studio has no roster to name the leaders from and no booking this module could have told.
        if (replaced.TenantId is not { } tenantValue)
            return;

        var tenant = new TenantId(tenantValue.Value);
        var slot = await _slots.FindAsync(new ScheduleSlotId(replaced.SlotId.Value), tenant, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return;

        var bookings = await _bookings.GetBySlotAsync(tenant, new BookingSlotId(replaced.SlotId.Value), cancellationToken).ConfigureAwait(false);
        var now = await _instructors.FindAsync(new StudioInstructorId(replaced.NewLeaderId.Value), tenant, cancellationToken).ConfigureAwait(false);
        var before = await _instructors.FindAsync(new StudioInstructorId(replaced.PreviousLeaderId.Value), tenant, cancellationToken).ConfigureAwait(false);
        if (now is null || before is null)
            return;

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
            ["ClassName"] = slot.Title,
            ["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
            ["Leader"] = now.DisplayName,
            ["PreviousLeader"] = before.DisplayName,
        };
        ConfidentialClassNotice.Neutralise(slot, parameters);

        foreach (var booking in bookings.Where(b => b.Status == BookingStatus.Confirmed && b.RequestedAtUtc < replaced.OccurredAtUtc))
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

        // D52-X25 — the student is pushed too when they have a device: «Термін» within 24 h of the class, «Інфо» later. The new and the previous leader's names stay out of the push (D22-P4).
        if (person is { } actor)
            await _push.RequestAsync(
                tenant, TemplateKey, EventRelation.Attends, actor, booking.Id.Value.ToString(), HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, classStartsAt, cancellationToken)
                .ConfigureAwait(false);
    }

    private sealed record SlotLeaderReplacedPayload(
        GuidValue? TenantId, GuidValue SlotId, GuidValue OriginalLeaderId, GuidValue PreviousLeaderId, GuidValue NewLeaderId, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
