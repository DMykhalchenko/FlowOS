// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Notifications;

// The first notification in FlowOS to travel by EVENT rather than by hand (ADR-0015, #2550).
//
// It replaces the call that used to sit inside EventDetailClient.RegisterAsync, wrapped in a try/catch
// that logged its own failure and moved on. That call could lose the message with no trace: if the
// process died between the booking's commit and the notification request, the student was booked and
// never told, and nothing recorded that anything was owed. BookingCreated is committed in the
// booking's own transaction, so the debt now survives the crash that used to erase it.
//
// It lives in the Web layer because Web is the composition root: Booking must not reference
// Notifications (AGENTS.md), and until the projection layer exists this is where two modules are
// allowed to meet (#1904).
// internal, not public — its constructor takes IStringLocalizer<SharedResource> (#5599), and SharedResource
// itself is internal (CS0051 otherwise); the same reason EmailTemplateResolver is internal.
internal sealed class BookingConfirmedNotificationHandler : IOutboxEventHandler
{
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    // #3893 built this for the host-addressed handlers, but the "does this channel have a deliverable
    // binding for this actor" question it asks is not host-specific — reused here rather than copied.
    private readonly HostChannelReachability _reachability;
    private readonly IScheduleSlotRepository _slots;
    private readonly ClassWhereLine _where;
    private readonly StudioTime _studioTime;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<BookingConfirmedNotificationHandler> _logger;
    private readonly UserManager<FlowOSUser>? _users;

    /// <summary>#11647 — the confirmation of a booking that has no studio: the person is addressed by their account, and the letter says what the teacher set for the session, its place and its price.</summary>
    public const string StudioLessTemplateKey = "booking.confirmed_solo";

    public BookingConfirmedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        HostChannelReachability reachability,
        IScheduleSlotRepository slots,
        ClassWhereLine where,
        StudioTime studioTime,
        IStringLocalizer<SharedResource> localizer,
        ILogger<BookingConfirmedNotificationHandler> logger,
        UserManager<FlowOSUser>? users = null)
    {
        _users = users;
        _requestNotification = requestNotification;
        _clients = clients;
        _reachability = reachability;
        _slots = slots;
        _where = where;
        _studioTime = studioTime;
        _localizer = localizer;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCreated).FullName!;

    // Email is the always-works channel (#3671 — PO decision): it needs no binding, so it is requested
    // unconditionally. Telegram is requested alongside it only when the client can actually be reached on
    // it (#4494) — a client with no linked platform actor, or a linked actor with no deliverable Telegram
    // binding, previously got a row that could only ever fail, three retries deep, on every booking.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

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
            // #11647 — «no CRM client» is not «nobody to tell»: a booking of a person (a PlatformActor subject — a student of a teacher who has no space) has an account to write to.
            // The rest of the message is left handled exactly as before.
            if (payload.Subject is { Kind: FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor } person
                && !string.Equals(payload.Source, nameof(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSource.WalkIn), StringComparison.Ordinal))
            {
                await NotifyPersonAsync(payload, new PlatformActorId(person.Id), message, cancellationToken).ConfigureAwait(false);
                return;
            }

            _logger.LogInformation(
                "Booking {BookingId} was created without a studio — no client to notify, nothing requested.",
                payload.BookingId.Value);
            return;
        }

        // #7328 / DEC-211 — a walk-in is admitted by the conductor with the person standing at the desk: «you are booked» would
        // arrive after the fact and say nothing they do not know. The payment confirmation (D42-C2) is a different handler and
        // still goes out.
        if (string.Equals(payload.Source, nameof(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSource.WalkIn), StringComparison.Ordinal))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var clientId = new ClientId(payload.ClientId.Value);
        var client = await _clients.FindAsync(clientId, tenantId, cancellationToken).ConfigureAwait(false);
        var channels = await ReachableChannelsAsync(tenantId, client, cancellationToken).ConfigureAwait(false);

        // #5599 — event identity + the destination, resolved here where the aggregate that names them is
        // still in hand (AGENTS.md → Required Content Contract: what happened, where it goes). Either read
        // can come back null/missing (a slot deleted since, a venue-less "Online" class); the resolvers
        // degrade to the parameter-free static text rather than leak a raw placeholder — the same rule
        // BookingHostNotifiedNotificationHandler already relies on.
        var slot = await _slots.FindAsync(new ScheduleSlotId(payload.SlotId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        // #5729 — the slot is already resolved above for ClassName/When/Where, so the exact event page
        // is reachable directly (no CorrelationKey resolution needed, unlike #2907's note on
        // NotificationTarget.cs). A slot deleted since booking degrades to the feed, same as the
        // parameter-free static text the fields below fall back to.
        var target = slot is not null ? NotificationTarget.ForEvent(slot.Id.Value) : "/me/feed";
        var sharedParameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = target };
        if (!string.IsNullOrWhiteSpace(slot?.Title))
            sharedParameters["ClassName"] = slot.Title;
        // #5599 — the studio's own local time, not the raw UTC instant: a class stored at 17:00Z reads as
        // 19:00/20:00 in Kyiv (StudioTime is the fix #3058/#945 already put in place for this exact class
        // of bug — WaitlistPromotedNotificationHandler.cs predates it and still gets this wrong; new code
        // must not repeat that).
        if (slot is not null)
            sharedParameters["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of());
        var where = await _where.ResolveAsync(slot, tenantId, cancellationToken).ConfigureAwait(false);
        if (where is not null)
            sharedParameters["Where"] = where;
        ConfidentialClassNotice.Neutralise(slot, sharedParameters);

        // Delivery is at-least-once, so this handler WILL sometimes see the same event twice — a
        // crash between the send and the stamp is enough. Idempotency is not added here: it already
        // exists, in the place that can actually enforce it. RequestNotificationHandler keys on
        // (tenant, recipient, correlation, channel, template) behind a filtered unique index, and the
        // correlation key is the booking's own id — so a replay collides with the row the first
        // attempt wrote and is refused by the database, not by a check that races.
        //
        // Each channel is requested independently: one channel's domain rejection (e.g. Telegram with no
        // bot configured) must not prevent the other (Email) from being requested at all.
        foreach (var channel in channels)
        {
            // #5599 — "where it landed" is channel-specific, so it is added per iteration rather than once:
            // Email gets the literal address it is about to be sent to (the same fact this page's delivery
            // caption reads back later, #3672's family), Telegram gets its own localized channel name — no
            // stable per-user Telegram "address" string exists cheaply enough to show one.
            var parameters = new Dictionary<string, string>(sharedParameters);
            string? deliveredTo;
            if (channel == NotificationChannel.Email)
            {
                deliveredTo = client is { IsErased: false } ? client.Email : null;
            }
            else
            {
                using var culture = NotificationCulture.Render();
                deliveredTo = _localizer["Notifications.Channel.Telegram"].Value;
            }
            if (!string.IsNullOrWhiteSpace(deliveredTo))
                parameters["DeliveredTo"] = deliveredTo;

            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        channel,
                        "booking.confirmed",
                        $"client:{payload.ClientId.Value}",
                        payload.BookingId.Value.ToString(),
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // Exactly the replay case above. The student already has the message; saying nothing is
                // the correct outcome, and letting this bubble would make the drain retry an event that
                // has, in fact, been fully handled.
            }
            // #2708 — ANY OTHER DOMAIN REJECTION IS PERMANENT FOR THIS EVENT, FOR THIS CHANNEL.
            //
            // A rejection is the domain saying no, and it will say no again: the channel is not configured, the
            // recipient names nobody, a rule refuses this notification. Letting it bubble makes the drain retry
            // an event that can never succeed — forever — and one poisoned message then sits at the head of an
            // ordered queue. So it is swallowed, and LOGGED: silence is what made the class invisible in the
            // first place (#2648, #2705). A non-domain fault (a NullReference, a broken DB) still bubbles, and
            // must: that one is a bug, and a retry can genuinely fix it. Swallowing per-channel, rather than
            // for the whole loop, is what lets Telegram's rejection leave Email untouched.
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the booking.confirmed notification on channel {Channel} for outbox message {OutboxId}: {Code}. "
                    + "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }
    }

    // #11647 — the person's own confirmation: addressed `actor:`, by e-mail (the address of their account, which delivery reads the same way), with the session as the teacher made it — its place (the free text the
    // teacher gave, since there is no hall) and its price. #12203 — and by Telegram when the person can be reached there (their own platform-bot chat, D52-X63g), so an account
    // signed in with Telegram and holding no e-mail is still told.
    private async Task NotifyPersonAsync(BookingCreatedPayload payload, PlatformActorId actorId, OutboxMessage message, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(payload.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (slot is null)
        {
            _logger.LogWarning("Booking {BookingId} of a person has no slot {SlotId} to describe: its person is not told. Not retried.", payload.BookingId.Value, payload.SlotId.Value);
            return;
        }

        // #12190 (owner 05.12) — the account's CONFIRMED address only: an address typed and never confirmed gets no letter.
        var address = _users is null ? null : await AccountEmail.ConfirmedAsync(_users, actorId.Value).ConfigureAwait(false);

        // The rows of a person who belongs to no studio are written under the platform; a class in a rented hall (DEC-276) names the hall's studio.
        var tenantId = payload.TenantId is { } placeTenant ? new TenantId(placeTenant.Value) : TenantId.Platform;

        var telegram = (await _reachability.FilterAsync([NotificationChannel.Telegram], tenantId, actorId, cancellationToken).ConfigureAwait(false)).Count > 0;
        if (string.IsNullOrWhiteSpace(address) && !telegram)
        {
            _logger.LogInformation("Booking {BookingId} of a person with no e-mail and no Telegram: nothing to send.", payload.BookingId.Value);
            return;
        }

        using var culture = NotificationCulture.Render();
        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
            ["ClassName"] = slot.Title,
            ["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
            ["Where"] = !string.IsNullOrWhiteSpace(slot.Location) ? slot.Location.Trim() : (await _where.ResolveAsync(slot, tenantId, cancellationToken).ConfigureAwait(false)) ?? string.Empty,
            ["Price"] = slot.PriceKopecks is > 0 ? AdminMoneyDisplay.Format(slot.PriceKopecks.Value) : AdminText.Get("State.HostLease.Free"),
        };
        if (string.IsNullOrEmpty(parameters["Where"]))
            parameters.Remove("Where");

        if (!string.IsNullOrWhiteSpace(address))
        {
            await RequestPersonAsync(
                NotificationChannel.Email, StudioLessTemplateKey, new Dictionary<string, string>(parameters) { ["DeliveredTo"] = address },
                tenantId, actorId, payload, message, cancellationToken).ConfigureAwait(false);
        }

        if (telegram)
        {
            // The Telegram text of a booking confirmation is the one a studio's student gets: the class, when and where.
            await RequestPersonAsync(
                NotificationChannel.Telegram, "booking.confirmed",
                new Dictionary<string, string>(parameters) { ["DeliveredTo"] = _localizer["Notifications.Channel.Telegram"].Value },
                tenantId, actorId, payload, message, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RequestPersonAsync(
        NotificationChannel channel,
        string templateKey,
        Dictionary<string, string> parameters,
        TenantId tenantId,
        PlatformActorId actorId,
        BookingCreatedPayload payload,
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId, channel, templateKey, $"actor:{actorId.Value}", payload.BookingId.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the person has the message.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning("Domain refused the {TemplateKey} notification on {Channel} for outbox message {OutboxId}: {Code}. Not retried.", templateKey, channel, message.Id, ex.Message);
        }
    }

    // #4494 — a CRM client is not necessarily a platform actor at all (never registered/logged in), and
    // Telegram bindings are looked up BY ACTOR, not by CRM client (ITelegramIdentityBindingRepository's
    // own doc). So an unlinked client has no actor id to check a binding for, and Telegram is skipped
    // rather than requested against nobody.
    private async Task<IReadOnlyList<NotificationChannel>> ReachableChannelsAsync(
        TenantId tenantId, Client? client, CancellationToken cancellationToken)
    {
        // #11914 — Email is «always works» only for a person who HAS an address: a client who booked with a phone alone has none, and a row requested
        // for them could only fail at dispatch and show in their bell as «Немає адреси для Email». No address, no e-mail attempt; the booking is
        // confirmed on the screen and by the calendar link (D52-X53).
        var hasAddress = await ClientEmailAddress.HasAsync(client, _users, cancellationToken).ConfigureAwait(false);
        var requestable = hasAddress ? Channels : [.. Channels.Where(c => c != NotificationChannel.Email)];
        return client?.LinkedActorId is { } actorId
            ? await _reachability.FilterAsync(requestable, tenantId, actorId, cancellationToken).ConfigureAwait(false)
            : hasAddress ? [NotificationChannel.Email] : [];
    }

    // #5599 — the display place text: the hall's name when the slot has one, the localized "Online" label
    // for a venue-less class (the same fallback ScheduleSlot.Create bakes into its own domain events at
    // creation time, ScheduleSlot.cs:260 — this handler cannot read that string back off the entity, so it
    // re-derives the same rule from the same field rather than inventing a second one). Rendered inside a
    // NotificationCulture scope: this is a resx lookup built at REQUEST time, before the letter's own
    // dispatch-time culture scope exists (NotificationCulture's own doc — same reasoning as the "When"
    // date format above, just for a translated string instead of a number).
    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCreatedPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue? ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        // #11647 — who the booking is for: a client of the studio, or (a studio-less booking) the person's account. Absent on a payload written before a reader needed it.
        SubjectPayload? Subject = null,
        // #7328 — BookingSource by NAME; absent on a payload written before the field existed, which reads as self-service.
        string? Source = null);

    private sealed record SubjectPayload(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
