// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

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
// Recipient resolution — the chain and the reasoning now live in BookingHostRecipientResolver (#3871),
// shared with this handler's cancellation sibling so the two cannot drift apart. If neither an instructor
// nor a Host account resolves, there is nobody to notify — logged, not thrown: an empty studio
// configuration is not a bug in this event's handling.
public sealed class BookingHostNotifiedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.host_notified";

    // #3680 — Messenger's dispatcher and template catalogue (#3710/#3864) had zero requesters: the
    // channel had transport and nobody who asked for it. This is the first, on the studio's own approved
    // CONFIRMED_EVENT_UPDATE template (booking.host_notified).
    private static readonly NotificationChannel[] Channels =
        [NotificationChannel.Email, NotificationChannel.Telegram, NotificationChannel.Messenger];

    private readonly BookingHostRecipientResolver _recipients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    private readonly IScheduleSlotRepository _slots;
    private readonly ILogger<BookingHostNotifiedNotificationHandler> _logger;

    public BookingHostNotifiedNotificationHandler(
        BookingHostRecipientResolver recipients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        IScheduleSlotRepository slots,
        ILogger<BookingHostNotifiedNotificationHandler> logger)
    {
        _recipients = recipients;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _clients = clients;
        _slots = slots;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCreatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_created_unreadable");

        // #6554 / DEC-119 — a venue-less booking (BookingSubject of a PlatformActorId) serializes TenantId and
        // ClientId as JSON null, so the payload's own fields are nullable and CHECKED rather than dereferenced —
        // the guard OrderOnBookingConfirmedHandler already carries for BookingConfirmed (#5255). There is no
        // studio and no CRM client to notify, so the message is left handled. Throwing instead poisoned it for
        // every OTHER subscriber of BookingCreated, because OutboxDrainer wraps all of one message's
        // subscribers in a single try/catch.
        if (payload.TenantId is null || payload.ClientId is null)
        {
            _logger.LogInformation(
                "Booking {BookingId} was created without a studio — no studio host to notify, nothing requested.",
                payload.BookingId.Value);
            return;
        }

        var tenantId = new TenantId(payload.TenantId.Value);

        var resolved = await _recipients
            .ResolveAsync(tenantId, new ScheduleSlotId(payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        if (resolved is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for booking {BookingId} on tenant {TenantId} — studio has no linked " +
                "instructor and no Host-role account. Not retried.",
                payload.BookingId.Value, tenantId.Value);
            return;
        }

        var recipient = RecipientRef.ForActor(resolved.Value.ActorId.Value).ToString();

        // #4139 — the destination, decided HERE, where which-branch-resolved-them is still known, and
        // carried on the notification. A linked instructor may be in another tenant entirely; the studio's
        // own Host is not. Nothing downstream can tell those apart from the template key, which is why the
        // card and the letter CTA had no destination at all until this was written down.
        var target = NotificationTarget.ForBookingHost(resolved.Value.Kind, payload.SlotId.Value, payload.BookingId.Value);

        // #3893 — ask which channels can actually reach this person BEFORE writing a row. A channel they
        // never connected produced a request that could only fail, three retries deep, on every single
        // notification. Email is never filtered out, so a host who has connected nothing still hears.
        var channels = await _reachability
            .FilterAsync(Channels, tenantId, resolved.Value.ActorId, cancellationToken)
            .ConfigureAwait(false);

        // #3890 — the client and class name, resolved from data already available to this handler (the
        // client the booking is for, the slot BookingHostRecipientResolver already joined through). Either
        // read can come back null (an erased client, a slot that was deleted since); a missing Name/ClassName
        // makes the resolvers degrade to the static text rather than leaking a raw placeholder.
        var parameters = await BuildParametersAsync(tenantId, payload.ClientId.Value, payload.SlotId.Value, target, cancellationToken).ConfigureAwait(false);

        // Same idempotency/rejection shape as BookingConfirmedNotificationHandler: delivery is at-least-once,
        // a replay collides with the row the first attempt wrote (unique on tenant/recipient/correlation/
        // channel/template) and is refused by the database rather than raced here; any other domain rejection
        // is permanent for this event on this channel and must not be retried forever.
        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        channel,
                        TemplateKey,
                        recipient,
                        payload.BookingId.Value.ToString(),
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
                    "Domain refused the booking.host_notified notification on channel {Channel} for outbox message {OutboxId}: {Code}. " +
                    "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> BuildParametersAsync(
        TenantId tenantId, Guid clientId, Guid slotId, string target, CancellationToken cancellationToken)
    {
        var client = await _clients
            .FindAsync(new ClientId(clientId), tenantId, cancellationToken)
            .ConfigureAwait(false);
        var slot = await _slots
            .FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        return BuildParameters(client, slot, target);
    }

    internal static IReadOnlyDictionary<string, string> BuildParameters(Client? client, ScheduleSlot? slot, string target)
    {
        // #4139 — first, and unconditionally: the two below are template data that degrades to static text
        // when it is missing, and this one is not template data at all. It is the destination, and a
        // notification that arrives without it is the defect, not a slightly plainer message.
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = target };

        if (client is not null && !client.IsErased)
        {
            parameters["Name"] = $"{client.FirstName} {client.LastName}".Trim();
            parameters[NotificationParameterKeys.SubjectClientId] = client.Id.Value.ToString();
        }

        if (!string.IsNullOrWhiteSpace(slot?.Title))
            parameters["ClassName"] = slot.Title;

        return parameters;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCreatedPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue? ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
