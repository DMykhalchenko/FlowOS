// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Notifications;

// #5623 — the first of three reminders in epic #5591: a person booked on an upcoming class is reminded
// before it starts. Owner ruling (2026-09-14): two stages, 24h and 2h before the slot's start; whichever
// channel the person has already enabled, Telegram preferred over Email, no separate channel picker for
// this reminder; an unpaid booking gets this reminder too — Booking carries no payment/settlement state at
// all (ADR-0017: an Order carries the ledger), so nothing in this due-query path can accidentally exclude
// one, and #5625 is the separate payment nudge. Venueless/practitioner-owned event participants are
// explicitly OUT OF SCOPE for this task (owner ruling) — a tenant-less slot is skipped, not handled.
//
// Composed in Web because it spans Scheduling (the slot's start time), Booking (who is confirmed on it) and
// Notifications (dispatch), and no module may reference another (#1904) — same shape as the #5624 sibling
// sweeper (UnclosedOccurrenceReminderSweeper).
//
// BOUNDED AND IDEMPOTENT WITHOUT A SECOND SOURCE OF TRUTH: "due" is read straight off ScheduleSlot's own
// TimeRange.StartUtc via the existing cross-tenant GetAllBookingOpenByDateRangeAsync query, at two windows
// instead of one — no reminder state is stored on the slot or the booking. Repeat sends within a stage are
// refused by Notifications' own correlation-key dedup (RequestNotificationCommand's unique index on
// tenant/recipient/correlation/channel/template); the correlation key carries the stage suffix so the two
// deadlines dedup independently of each other.
//
// All window comparisons are plain UTC-to-UTC (TimeRange.StartUtc is true UTC per the #3058 fix) — no
// timezone math decides WHEN to fire. StudioTime is only used for the message's own "When" text, exactly as
// BookingConfirmedNotificationHandler already does for booking.confirmed.
internal sealed class ParticipantReminderSweeper
{
    public const string TemplateKey = "booking.reminder.upcoming";

    internal const string Stage24h = "H24";
    internal const string Stage2h = "H2";

    internal static readonly TimeSpan Stage24hOffset = TimeSpan.FromHours(24);
    internal static readonly TimeSpan Stage2hOffset = TimeSpan.FromHours(2);

    // D52-X25, DEC-454: the leader of a class is pushed once, class «Зараз», ahead by their own countdown threshold (CountdownThresholdDefault.LeaderPush when they never
    // picked one; «off» = no push). The window runs from NOW to the threshold plus this width: on time the push comes up to 15 minutes before the threshold, and a tick that
    // runs late still catches a class that started to fall in the gap between two windows (a window one tick wide would skip it, and nobody would know a reminder was
    // owed — the reason the stages above are wider than the tick too, #5624). The correlation key below keeps the overlap from sending twice, also after the threshold is changed.
    internal static readonly TimeSpan LeaderWindowWidth = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LongestLeaderLead = LeadOf(Enum.GetValues<CountdownThreshold>().Max());
    internal const string StageLeader = "LEAD";
    public const string LeaderTemplateKey = "booking.reminder.leader";

    // Wider than the sweep's own tick interval (ParticipantReminderOptions.PollInterval) so a slot starting
    // between two ticks is never skipped — the correlation-key dedup above is what makes the resulting
    // overlap safe rather than duplicative, the same reasoning #5624's doubled-cutoff design relies on.
    internal static readonly TimeSpan WindowWidth = TimeSpan.FromMinutes(30);

    // Priority Telegram → Email (owner ruling): HostChannelReachability.FilterAsync preserves this order
    // and includes Email unconditionally (it needs no binding), so the reachable list is never empty and
    // its first element is always the higher-priority channel that can actually be reached.
    private static readonly NotificationChannel[] PreferredChannels =
        [NotificationChannel.Telegram, NotificationChannel.Email];

    private readonly IScheduleSlotRepository _slots;
    private readonly IBookingRepository _bookings;
    private readonly IClientRepository _clients;
    private readonly IStudioInstructorRepository _instructors;
    private readonly GetCountdownPreferenceHandler _countdown;
    private readonly HostPushRequester _push;
    private readonly HostChannelReachability _reachability;
    private readonly DispatchByUrgencyHandler _dispatcher;
    private readonly StudioTime _studioTime;
    private readonly ClassWhereLine _where;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<ParticipantReminderSweeper> _logger;
    private readonly Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? _users;
    private readonly FamilyAddressee? _family;

    public ParticipantReminderSweeper(
        IScheduleSlotRepository slots,
        IBookingRepository bookings,
        IClientRepository clients,
        IStudioInstructorRepository instructors,
        GetCountdownPreferenceHandler countdown,
        HostPushRequester push,
        HostChannelReachability reachability,
        DispatchByUrgencyHandler dispatcher,
        StudioTime studioTime,
        ClassWhereLine where,
        IStringLocalizer<SharedResource> localizer,
        ILogger<ParticipantReminderSweeper> logger,
        Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? users = null,
        FamilyAddressee? family = null)
    {
        _family = family;
        _slots = slots;
        _bookings = bookings;
        _clients = clients;
        _instructors = instructors;
        _countdown = countdown;
        _push = push;
        _reachability = reachability;
        _dispatcher = dispatcher;
        _studioTime = studioTime;
        _where = where;
        _localizer = localizer;
        _logger = logger;
        _users = users;
    }

    // Returns the number of reminder notifications actually requested this sweep (for logging only —
    // callers must not infer booking counts from it, since one slot can produce any number of reminders,
    // one per confirmed participant, and one participant can produce zero if every channel refuses).
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sent = 0;
        sent += await SweepStageAsync(now, Stage24hOffset, Stage24h, cancellationToken).ConfigureAwait(false);
        sent += await SweepStageAsync(now, Stage2hOffset, Stage2h, cancellationToken).ConfigureAwait(false);
        sent += await SweepLeaderAsync(now, cancellationToken).ConfigureAwait(false);
        return sent;
    }

    // D52-X25 — one push to the leader of a class that has at least one confirmed booking: the instructor linked to an account. A host who is not the leader gets none,
    // and a class with no studio is out of scope here as it is for the participants' reminder above.
    private async Task<int> SweepLeaderAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var slots = await _slots.GetAllBookingOpenByDateRangeAsync(now, now + LongestLeaderLead + LeaderWindowWidth, cancellationToken).ConfigureAwait(false);
        var sent = 0;

        foreach (var slot in slots)
        {
            if (slot.TenantId is not { } tenantId || slot.InstructorId is not { } instructorId)
                continue;

            try
            {
                var instructor = await _instructors.FindAsync(instructorId, tenantId, cancellationToken).ConfigureAwait(false);
                if (instructor?.LinkedActorId is not { } leader)
                    continue;

                var threshold = await _countdown
                    .HandleAsync(new GetCountdownPreferenceQuery(leader, CountdownThresholdDefault.LeaderPush), cancellationToken)
                    .ConfigureAwait(false);
                if (threshold == CountdownThreshold.Off || slot.ScheduledRange.StartUtc >= now + LeadOf(threshold) + LeaderWindowWidth)
                    continue;

                var bookings = await _bookings.GetBySlotAsync(tenantId, new BookingSlotId(slot.Id.Value), cancellationToken).ConfigureAwait(false);
                if (!bookings.Any(b => b.Status == BookingStatus.Confirmed))
                    continue;

                var parameters = new Dictionary<string, string>
                {
                    [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
                    ["ClassName"] = slot.Title,
                    ["When"] = WhenText(slot),
                };
                if (await _where.ResolveAsync(slot, tenantId, cancellationToken).ConfigureAwait(false) is { } where)
                    parameters["Where"] = where;
                ConfidentialClassNotice.Neutralise(slot, parameters);

                if (await _push.RequestAsync(
                        tenantId, LeaderTemplateKey, EventRelation.Leads, leader, $"{slot.Id.Value}:{StageLeader}", parameters, isRequeue: false, cancellationToken)
                    .ConfigureAwait(false))
                    sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to remind the leader of ScheduleSlot {SlotId}", slot.Id.Value);
            }
        }

        return sent;
    }

    private static TimeSpan LeadOf(CountdownThreshold threshold) => TimeSpan.FromMinutes((int)threshold);

    private async Task<int> SweepStageAsync(
        DateTimeOffset now, TimeSpan offset, string stage, CancellationToken cancellationToken)
    {
        var from = now + offset;
        var to = from + WindowWidth;

        var slots = await _slots.GetAllBookingOpenByDateRangeAsync(from, to, cancellationToken).ConfigureAwait(false);
        var sent = 0;

        foreach (var slot in slots)
        {
            // Owner scope (2026-09-14): venueless/practitioner-owned participants are out of scope for now.
            if (slot.TenantId is not { } tenantId)
                continue;

            try
            {
                sent += await RemindForSlotAsync(slot, tenantId, stage, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One slot's failure must not abort the sweep for the rest — same reasoning as
                // UnclosedOccurrenceReminderSweeper's own per-occurrence catch (#5624).
                _logger.LogWarning(ex, "Failed to sweep {Stage} reminders for ScheduleSlot {SlotId}", stage, slot.Id.Value);
            }
        }

        return sent;
    }

    private async Task<int> RemindForSlotAsync(
        ScheduleSlot slot, TenantId tenantId, string stage, CancellationToken cancellationToken)
    {
        var bookings = await _bookings
            .GetBySlotAsync(tenantId, new BookingSlotId(slot.Id.Value), cancellationToken)
            .ConfigureAwait(false);

        var allConfirmed = bookings.Where(b => b.Status == BookingStatus.Confirmed).ToList();
        if (allConfirmed.Count == 0)
            return 0;

        // #7480 — a practitioner's class in a rented hall is booked by the student's PlatformActor under this
        // tenant: no studio Client exists for them (booking.ClientId throws), and the reminder goes to the actor.
        var confirmed = allConfirmed.Where(b => b.SubjectKind == BookingSubjectKind.Client).ToList();

        // #2506-shaped batch lookup: N confirmed bookings on one slot would otherwise cost N FindAsync
        // calls on a circuit-scoped DbContext — GetByIdsAsync resolves the whole set in one round-trip.
        // Booking.ClientId and CRM.ClientId are distinct value objects over the same Guid (modules never
        // reference each other's types) — converted here, in Web, where the two meet.
        var clientIds = confirmed
            .Select(b => new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(b.ClientId.Value))
            .Distinct()
            .ToList();
        var clients = await _clients.GetByIdsAsync(tenantId, clientIds, cancellationToken).ConfigureAwait(false);
        var clientById = clients.ToDictionary(c => c.Id);

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
            ["ClassName"] = slot.Title,
            ["When"] = WhenText(slot),
            ["HoursBefore"] = stage == Stage24h ? "24" : "2",
        };
        // D52-P8 (owner 09.11 22:09): the person is about to leave, so the reminder says WHERE — hall · address · its «Уточнення»; absent when nothing resolves, and the letter then reads as before.
        if (await _where.ResolveAsync(slot, tenantId, cancellationToken).ConfigureAwait(false) is { } where)
            parameters["Where"] = where;
        ConfidentialClassNotice.Neutralise(slot, parameters);

        var sent = 0;
        foreach (var booking in allConfirmed.Where(b => b.SubjectKind == BookingSubjectKind.PlatformActor))
        {
            sent += await RemindOneAsync(
                tenantId, booking, booking.Subject.Id, null, true, stage, parameters, cancellationToken).ConfigureAwait(false);
        }

        foreach (var booking in confirmed)
        {
            var crmClientId = new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(booking.ClientId.Value);
            if (!clientById.TryGetValue(crmClientId, out var client) || client.IsErased)
                continue;

            var (told, childName) = _family is null
                ? (client, null)
                : await _family.ForAsync(tenantId, client, booking.MembershipId, cancellationToken).ConfigureAwait(false);

            sent += await RemindOneAsync(
                tenantId, booking, told!.LinkedActorId?.Value, told.Id.Value, await ClientEmailAddress.HasAsync(told, _users, cancellationToken).ConfigureAwait(false), stage, ChildClassName.Add(parameters, childName), cancellationToken)
                .ConfigureAwait(false);
        }

        return sent;
    }

    // #6978 / DEC-163 rule 4 — a reminder for an online class says so, and says nothing else about the room: the
    // link never travels in a reminder, the deep link into the event page is how a confirmed participant reaches
    // it. The word rides on «When» ("7 жовтня, 18:00 · онлайн") because the letter template names no place and
    // an in-person reminder must stay exactly as it was.
    private string WhenText(ScheduleSlot slot)
    {
        var when = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of());
        if (slot.Format != ClassFormat.Online)
            return when;

        using var culture = NotificationCulture.Render();
        return $"{when} · {_localizer["Notifications.Where.Online"].Value}";
    }

    private async Task<int> RemindOneAsync(
        TenantId tenantId,
        BookingAggregate booking,
        Guid? linkedActorId,
        Guid? clientId,
        bool hasEmailAddress,
        string stage,
        IReadOnlyDictionary<string, string> parameters,
        CancellationToken cancellationToken)
    {
        var channels = linkedActorId is { } actorId
            ? await _reachability.FilterAsync(PreferredChannels, tenantId, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false)
            : [NotificationChannel.Email];

        // #11922 — a client with no address has no e-mail to attempt (a person with an account is addressed by it, unchanged).
        if (!hasEmailAddress)
            channels = [.. channels.Where(c => c != NotificationChannel.Email)];

        var recipientRef = linkedActorId is { } actor
            ? RecipientRef.ForActor(actor).ToString()
            : RecipientRef.ForClient(clientId!.Value).ToString();

        var correlationKey = $"{booking.Id.Value}:{stage}";

        // DEC-265 (D22-R2) — a reminder of a class within 24 hours is «Термін»: push when the person has a device, otherwise the first
        // reachable of Telegram → Email, and the Telegram / Email request is held behind the push as its fallback (D22-R4).
        try
        {
            var result = await _dispatcher.HandleAsync(
                new DispatchByUrgencyCommand(tenantId, UrgencyClass.Deadline, TemplateKey, recipientRef, correlationKey, parameters, channels),
                cancellationToken).ConfigureAwait(false);
            // A repeat (already reminded at this stage) and a muted channel both come back as nothing requested — the right outcome of a re-sweep.
            return result.Requested.Count > 0 ? 1 : 0;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(ex, "{TemplateKey} reminder refused for booking {BookingId}.", TemplateKey, booking.Id.Value);
        }

        return 0;
    }
}
