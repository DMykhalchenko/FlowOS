// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Web.Notifications;

/// <summary>
/// D50-E9 (#7678, board ScnNotify) — the person whose booking the space proposes to move is told by push and Telegram, on whichever of the two reaches them. In the app the
/// «Потребує дії» row of the proposal says it already, so no in-app row is written; the correlation key is the proposal, so a redelivery is refused as a duplicate. A proposal
/// that is no longer open by the time this runs tells nobody.
/// </summary>
internal sealed class BookingTransferProposedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.transfer_proposed";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Telegram];

    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly IPractitionerProfileRepository _practitioners;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly HostPushRequester _push;
    private readonly StudioTime _studioTime;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<BookingTransferProposedNotificationHandler> _logger;

    public BookingTransferProposedNotificationHandler(
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        IPractitionerProfileRepository practitioners,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        HostPushRequester push,
        StudioTime studioTime,
        IStringLocalizer<SharedResource> localizer,
        ILogger<BookingTransferProposedNotificationHandler> logger)
    {
        _bookings = bookings;
        _slots = slots;
        _practitioners = practitioners;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _push = push;
        _studioTime = studioTime;
        _localizer = localizer;
        _logger = logger;
    }

    public string EventType => typeof(BookingTransferProposed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var proposed = JsonSerializer.Deserialize<BookingTransferProposed>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var proposal = await _bookings.FindTransferProposalAsync(proposed.BookingId, cancellationToken).ConfigureAwait(false);
        if (proposal is not { IsOpenTransferProposal: true })
            return;

        var original = (await _bookings.GetByIdsAsync([proposed.FromBookingId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var to = await _slots.FindByIdAsync(new ScheduleSlotId(proposed.SlotId.Value), cancellationToken).ConfigureAwait(false);
        var from = original is null ? null : await _slots.FindByIdAsync(new ScheduleSlotId(original.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (to is null || from is null)
            return;

        var profile = await _practitioners.FindByActorAsync(proposed.HostActorId, cancellationToken).ConfigureAwait(false);
        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = "/me/feed",
            ["ClassName"] = to.Title,
            ["From"] = Moment(from.ScheduledRange.StartUtc),
            ["To"] = Moment(to.ScheduledRange.StartUtc),
            ["Proposer"] = string.IsNullOrWhiteSpace(profile?.DisplayName) ? Unnamed() : profile.DisplayName,
        };
        ConfidentialClassNotice.Neutralise(to, parameters);
        ConfidentialClassNotice.Neutralise(from, parameters);

        var person = proposed.AnswerActorId;
        var recipient = RecipientRef.ForActor(person.Value).ToString();
        var correlationKey = proposed.BookingId.Value.ToString();
        foreach (var channel in await _reachability.FilterAsync(Channels, TenantId.Platform, person, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        proposed.TenantIdOrNull, channel, TemplateKey, recipient, correlationKey, parameters, IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery replaying an event already handled: the person has the message.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
            }
        }

        await _push.RequestAsync(proposed.TenantIdOrNull, TemplateKey, EventRelation.Attends, person, correlationKey, parameters, message.WasRequeued, cancellationToken)
            .ConfigureAwait(false);
    }

    private string Moment(DateTimeOffset utc) => _studioTime.ToDisplay(utc).ToString("ddd d MMMM, HH:mm", NotificationCulture.Of());

    private string Unnamed()
    {
        using var scope = NotificationCulture.Render();
        return _localizer["TransferProposal.UnnamedHost"].Value;
    }
}
