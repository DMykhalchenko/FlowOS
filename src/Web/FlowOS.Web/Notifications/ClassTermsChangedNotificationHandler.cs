// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Monetary;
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
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #8129 (owner 2026-10-20) — the TIME, PLACE or PRICE of a class changed in one edit (<see cref="ClassTermsChanged"/>): every person who HOLDS a confirmed
/// booking made BEFORE the change is told once per channel — in-app and e-mail, e-mail mandatory because the edit changes what they agreed to. Nothing that
/// reaches people consumed <c>ScheduleUpdated</c>, and the booking promise of the edit screen («Зміна часу, місця чи ціни сповістить записаних») had no mechanism.
/// </summary>
/// <remarks>
/// Composed in Web because it spans Scheduling (the class, the halls), Booking (who holds a seat), CRM (the client's linked account) and Notifications; the
/// modules reference none of each other. Shaped like <see cref="ClassMovedOnlineNotificationHandler"/>, with three deliberate differences: the channels are
/// in-app + e-mail, the dedup key is the EDIT (<c>{bookingId}:{changeId}</c>, so two edits of one class tell a person twice and a replay of one tells them once),
/// and a class with no studio is not skipped — its bookings are read by slot id and its recipients are people, addressed with a null tenant (DEC-366).
/// Each person is told only about THEIR booking: one request per booking, parameters that are facts of the class, never a name or a roster. A booking's price is
/// fixed on its Payments Order at confirmation, so the price line says outright that a new price applies to new bookings only (a draft wording the owner edits).
/// The price line is left out for a booking that does not pay the class price — a first class or one a membership covers (#12057).
/// Behind <c>Release.Notifications.ClassTermsChanged</c> (default off).
/// </remarks>
internal sealed class ClassTermsChangedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.terms_changed";

    // Telegram later, through the platform binding (owner): add it here and the reachability filter below already drops an unreachable person.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.InApp, NotificationChannel.Email];

    // A hall name is free text the domain does not cap; a letter is not the place for a paragraph.
    private const int MaxNameLength = 200;
    private const string NoHall = "—";

    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly IHallRepository _halls;
    private readonly IClientRepository _clients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IReleaseFlagGate _flags;
    private readonly HostPushRequester _push;
    private readonly ILogger<ClassTermsChangedNotificationHandler> _logger;
    private readonly Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? _users;
    private readonly FamilyAddressee? _family;

    public ClassTermsChangedNotificationHandler(
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        IHallRepository halls,
        IClientRepository clients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        IStringLocalizer<SharedResource> localizer,
        IReleaseFlagGate flags,
        HostPushRequester push,
        ILogger<ClassTermsChangedNotificationHandler> logger,
        Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? users = null,
        FamilyAddressee? family = null)
    {
        _family = family;
        _bookings = bookings;
        _slots = slots;
        _halls = halls;
        _clients = clients;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _studioTime = studioTime;
        _localizer = localizer;
        _flags = flags;
        _push = push;
        _logger = logger;
        _users = users;
    }

    public string EventType => typeof(ClassTermsChanged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // Dark by default (Release.Notifications.ClassTermsChanged): this tells real people, by an e-mail they cannot unsubscribe from, and the edit that raises the event
        // comes from the flat form as well as the wizard. Returning here marks the message handled, so what changed while the flag was off is NOT told later — deliberate:
        // a notice that arrives weeks after an edit is worse than none.
        if (!_flags.IsEnabled(ReleaseFlags.NotificationsClassTermsChanged))
            return;

        var changed = JsonSerializer.Deserialize<ClassTermsChangedPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        TenantId? tenant = changed.TenantId is { } tenantValue ? new TenantId(tenantValue.Value) : null;
        var slotId = new ScheduleSlotId(changed.SlotId.Value);

        var slot = tenant is { } studio
            ? await _slots.FindAsync(slotId, studio, cancellationToken).ConfigureAwait(false)
            : await _slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);

        // The class as the event named it: a slot found by id alone must belong to the SAME owner scope the event came from, tenant or none.
        if (slot is null || slot.TenantId != tenant)
            return;

        var bookingSlotId = new BookingSlotId(changed.SlotId.Value);
        var bookings = tenant is { } scope
            ? await _bookings.GetBySlotAsync(scope, bookingSlotId, cancellationToken).ConfigureAwait(false)
            : await _bookings.GetBySlotIdsAsync([bookingSlotId], cancellationToken).ConfigureAwait(false);

        // Confirmed, and made before this change: a booking made after it knew the new terms. `ConfirmedAtUtc` is when the seat became theirs.
        var toTell = bookings.Where(b => b.Status == BookingStatus.Confirmed && (b.ConfirmedAtUtc ?? b.RequestedAtUtc) < changed.ChangedAtUtc).ToList();
        if (toTell.Count == 0)
            return;

        var changes = await DescribeAsync(changed, tenant, cancellationToken).ConfigureAwait(false);
        foreach (var booking in toTell)
        {
            // #12057 — the price line names the CLASS price. A first class (its own trial price, or free) or a class a membership covers was never
            // booked at it, so that person is not told a price that is not theirs; a change that was only the price tells them nothing.
            var text = PaysTheClassPrice(booking) ? changes.WithPrice : changes.WithoutPrice;
            if (text.Length == 0)
                continue;

            var parameters = new Dictionary<string, string>
            {
                [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
                ["ClassName"] = Clamp(slot.Title),
                ["When"] = _studioTime.ToDisplay(changed.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
                ["Changes"] = text,
            };
            ConfidentialClassNotice.Neutralise(slot, parameters);
            await TellAsync(booking, tenant, changed.PreviousStartUtc < changed.StartUtc ? changed.PreviousStartUtc : changed.StartUtc, parameters, changed.ChangeId, message, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool PaysTheClassPrice(BookingAggregate booking) => !booking.IsTrial && booking.MembershipId is null;

    // «час: … → …; місце: … → …; ціна: … → …» — composed NOW, in the product's default language: the e-mail worker renders subject and body in that culture but a
    // parameter value is fixed when the request is built, so building it in the process's culture would make one letter half Ukrainian and half English.
    private async Task<(string WithPrice, string WithoutPrice)> DescribeAsync(ClassTermsChangedPayload changed, TenantId? tenant, CancellationToken cancellationToken)
    {
        var hallNames = changed.Changed.HasFlag(ClassTermsChange.Place) && tenant is { } studio
            ? (await ResolveHallNameAsync(changed.PreviousHallId, studio, cancellationToken).ConfigureAwait(false),
               await ResolveHallNameAsync(changed.HallId, studio, cancellationToken).ConfigureAwait(false))
            : (NoHall, NoHall);

        // #12684 — a class with no hall is named by its address, on either side of the move.
        if (changed.PreviousHallId is null && !string.IsNullOrWhiteSpace(changed.PreviousLocation))
            hallNames.Item1 = Clamp(changed.PreviousLocation);
        if (changed.HallId is null && !string.IsNullOrWhiteSpace(changed.Location))
            hallNames.Item2 = Clamp(changed.Location);

        using var scope = NotificationCulture.Render();
        var culture = NotificationCulture.Of();
        var parts = new List<string>(3);

        if (changed.Changed.HasFlag(ClassTermsChange.Time))
        {
            parts.Add(string.Format(
                culture, _localizer["Notifications.TermsChanged.Time"].Value,
                Moment(changed.PreviousStartUtc), Moment(changed.StartUtc)));
        }

        if (changed.Changed.HasFlag(ClassTermsChange.Place))
            parts.Add(string.Format(culture, _localizer["Notifications.TermsChanged.Place"].Value, hallNames.Item1, hallNames.Item2));

        var withoutPrice = string.Join("; ", parts);
        if (changed.Changed.HasFlag(ClassTermsChange.Price))
        {
            parts.Add(string.Format(
                culture, _localizer["Notifications.TermsChanged.Price"].Value, Price(changed.PreviousPriceKopecks), Price(changed.PriceKopecks)));
        }

        return (string.Join("; ", parts), withoutPrice);

        string Moment(DateTimeOffset utc) => _studioTime.ToDisplay(utc).ToString("d MMMM, HH:mm", culture);
    }

    private string Price(long? kopecks) => kopecks is { } k && k > 0
        ? string.Format(NotificationCulture.Of(), _localizer["Notifications.TermsChanged.PriceValue"].Value, Money.FromKopecks(k).Uah.ToString("0.##", NotificationCulture.Of()))
        : _localizer["Notifications.TermsChanged.Free"].Value;

    private async Task<string> ResolveHallNameAsync(GuidValue? hallId, TenantId tenant, CancellationToken cancellationToken)
    {
        if (hallId is not { } id)
            return NoHall;

        var hall = await _halls.FindAsync(new HallId(id.Value), tenant, cancellationToken).ConfigureAwait(false);
        return hall is null ? NoHall : Clamp(hall.Name);
    }

    private static string Clamp(string value) => value.Length <= MaxNameLength ? value : value[..MaxNameLength];

    private async Task TellAsync(
        BookingAggregate booking, TenantId? tenant, DateTimeOffset classStartsAt, IReadOnlyDictionary<string, string> parameters, Guid changeId, OutboxMessage message,
        CancellationToken cancellationToken)
    {
        string recipient;
        IReadOnlyList<NotificationChannel> channels;
        PlatformActorId? person = null;
        if (booking.SubjectKind == BookingSubjectKind.Client)
        {
            // A CRM client is a studio's record, so there is a tenant to read it in; a class with none has only people as subjects.
            var client = tenant is { } studio
                ? await _clients.FindAsync(new CrmClientId(booking.SubjectId), studio, cancellationToken).ConfigureAwait(false)
                : null;
            Guid? told = null;
            if (_family is not null && tenant is { } place)
            {
                var family = await _family.ForAsync(place, client, booking.MembershipId, cancellationToken).ConfigureAwait(false);
                (client, parameters) = (family.Client, ChildClassName.Add(parameters, family.ChildName));
                told = family.ChildName is null ? null : family.Client!.Id.Value;
            }
            person = client?.LinkedActorId;
            recipient = RecipientRef.ForClient(told ?? booking.SubjectId).ToString();
            channels = client?.LinkedActorId is { } linked && tenant is { } clientTenant
                ? await _reachability.FilterAsync(Channels, clientTenant, linked, cancellationToken).ConfigureAwait(false)
                : [NotificationChannel.Email];   // a client with no account has no inbox to read an in-app notice in
            channels = await ClientEmailAddress.RequestableAsync(client, channels, _users, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            person = new PlatformActorId(booking.SubjectId);
            recipient = RecipientRef.ForActor(booking.SubjectId).ToString();
            channels = await _reachability.FilterAsync(Channels, TenantId.Platform, new PlatformActorId(booking.SubjectId), cancellationToken)
                .ConfigureAwait(false);
        }

        // One edit, one person, one channel: the edit's id is in the key, so a replay of the same edit is a duplicate and a second edit is not.
        var correlation = $"{booking.Id.Value:N}:{changeId:N}";

        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(tenant, channel, TemplateKey, recipient, correlation, parameters, IsRequeue: message.WasRequeued),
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
                tenant, TemplateKey, EventRelation.Attends, actor, correlation, HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, classStartsAt, cancellationToken)
                .ConfigureAwait(false);
    }

    private sealed record ClassTermsChangedPayload(
        GuidValue? TenantId,
        GuidValue SlotId,
        Guid ChangeId,
        DateTimeOffset ChangedAtUtc,
        ClassTermsChange Changed,
        DateTimeOffset PreviousStartUtc,
        DateTimeOffset PreviousEndUtc,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtc,
        GuidValue? PreviousHallId,
        GuidValue? HallId,
        long? PreviousPriceKopecks,
        long? PriceKopecks,
        string? PreviousLocation = null,
        string? Location = null);

    private sealed record GuidValue(Guid Value);
}
