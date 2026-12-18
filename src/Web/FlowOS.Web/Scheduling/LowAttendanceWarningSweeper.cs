// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;

namespace FlowOS.Web.Scheduling;

// #7677 (D50-S4, DEC-356 item 4; owner D52-X85) — «Мало записаних»: before a class whose own «Нагадати» minimum is not met (at the space's hours, D52-X90), the leader and
// the owner of the space are told «записано N з M · провести / перенести / скасувати». Opened by the clock, as MinBookingsCancelSweeper is: the moment is a time and nothing announces
// a time. «Мало» is the class's own «Нагадати» minimum (RemindBelowCount, #13155, D52-X104), never the cancel rule's: a class has one of nothing, remind and cancel, so a class the system cancels is not also reminded; a class with no reminder is never warned. «Once per class» is the notification's
// correlation key (the class), so a second sweep, or a count that moves, asks again and is refused as a duplicate by the database — no column on the slot. Dark behind the same flag as the
// rule it reads (Release.Scheduling.MinBookingsCancel): no class has a reminder until the screens that set it exist.
public sealed class LowAttendanceWarningSweeper
{
    public const string TemplateKey = "class.low_attendance";

    // The widest reminder a space can choose (Tenant.LowAttendanceWarningAllowedHours): every class inside it is a candidate, and each is then judged against its own space's hours.
    private static readonly TimeSpan WidestThreshold = TimeSpan.FromHours(Tenant.LowAttendanceWarningAllowedHours.Max());

    private readonly IScheduleSlotRepository _slots;
    private readonly ISlotBookedCountReader _booked;
    private readonly BookingHostRecipientResolver _recipients;
    private readonly ITenantHostResolver _hosts;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly HostPushRequester _push;
    private readonly CreateActionItemHandler _createItem;
    private readonly ITenantRepository _tenants;
    private readonly StudioTime _studioTime;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<LowAttendanceWarningSweeper> _logger;

    public LowAttendanceWarningSweeper(
        IScheduleSlotRepository slots,
        ISlotBookedCountReader booked,
        BookingHostRecipientResolver recipients,
        ITenantHostResolver hosts,
        RequestNotificationHandler requestNotification,
        HostPushRequester push,
        CreateActionItemHandler createItem,
        ITenantRepository tenants,
        StudioTime studioTime,
        IReleaseFlagGate flags,
        ILogger<LowAttendanceWarningSweeper> logger)
    {
        _slots = slots;
        _booked = booked;
        _recipients = recipients;
        _hosts = hosts;
        _requestNotification = requestNotification;
        _push = push;
        _createItem = createItem;
        _tenants = tenants;
        _studioTime = studioTime;
        _flags = flags;
        _logger = logger;
    }

    // Returns how many classes were warned for the first time. `now` is passed in so the moment is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.SchedulingMinBookingsCancel))
            return 0;

        var candidates = await _slots.GetAllBookingOpenByDateRangeAsync(now, now + WidestThreshold, cancellationToken).ConfigureAwait(false);

        var warned = 0;
        var hoursOf = new Dictionary<TenantId, int>();
        foreach (var slot in candidates.Where(slot => slot.RemindBelowCount is not null))
        {
            // One class's failure must not starve the ones behind it: it is tried again on the next sweep.
            try
            {
                // A class with no space (a teacher's own) has the default; a space that never chose has it too.
                var hours = slot.TenantId is { } space ? await HoursOfAsync(space, hoursOf, cancellationToken).ConfigureAwait(false) : Tenant.DefaultLowAttendanceWarningHours;
                if (slot.ScheduledRange.StartUtc - now > TimeSpan.FromHours(hours))
                    continue;

                if (await WarnAsync(slot, now, cancellationToken).ConfigureAwait(false))
                    warned++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "LowAttendance: class {SlotId} skipped this sweep.", slot.Id.Value);
            }
        }

        return warned;
    }

    private async Task<int> HoursOfAsync(TenantId space, Dictionary<TenantId, int> known, CancellationToken cancellationToken)
    {
        if (known.TryGetValue(space, out var hours))
            return hours;

        hours = (await _tenants.FindAsync(space, cancellationToken).ConfigureAwait(false))?.LowAttendanceWarningHours ?? Tenant.DefaultLowAttendanceWarningHours;
        known[space] = hours;
        return hours;
    }

    private async Task<bool> WarnAsync(ScheduleSlot slot, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var booked = await _booked.CountAsync(slot.Id, cancellationToken).ConfigureAwait(false);
        if (booked >= slot.RemindBelowCount)
            return false;

        // The leader may have the exact count and the class's name. The space gets them only for a class of its own that is not confidential: a confidential class is a neutral row for
        // anyone but its leader (no name, no count: the space sees a count only from three, and the row does not say it), and a practitioner's class in the hall (rented) is not the hall's to
        // move or cancel, so the hall's owner is not warned at all (D52-X85 item 7; the owner kind alone is the test, as the hall's roster is a count whatever the booking route).
        var leaders = new List<PlatformActorId>();
        var space = new List<PlatformActorId>();
        var rentedOut = slot.Owner.Kind == SlotOwnerKind.Practitioner;
        if (slot.TenantId is { } studio)
        {
            if (await _recipients.ResolveAsync(studio, slot.Id, cancellationToken).ConfigureAwait(false) is { } resolved)
                (resolved.Kind == BookingHostRecipientKind.LinkedInstructor ? leaders : space).Add(resolved.ActorId);
            if (await _hosts.ResolveHostActorAsync(studio, cancellationToken).ConfigureAwait(false) is { } host)
                space.Add(host);
        }

        if (rentedOut)
        {
            leaders.Add(new PlatformActorId(slot.Owner.Id));
            space.Clear();
        }

        var leaderParameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.Id.Value),
            ["ClassName"] = slot.Title,
            ["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("HH:mm", NotificationCulture.Of()),
            ["Booked"] = booked.ToString(CultureInfo.InvariantCulture),
            ["Capacity"] = (slot.Capacity ?? 0).ToString(CultureInfo.InvariantCulture),
        };
        var spaceParameters = new Dictionary<string, string>(leaderParameters);
        if (ConfidentialClassNotice.Applies(slot))
        {
            ConfidentialClassNotice.Neutralise(slot, spaceParameters);
            spaceParameters.Remove("Booked");
            spaceParameters.Remove("Capacity");
        }

        var recipients = leaders.Distinct().Select(actor => (actor, leaderParameters, EventRelation.Leads))
            .Concat(space.Distinct().Except(leaders).Select(actor => (actor, spaceParameters, EventRelation.Hosts)))
            .ToList();

        var first = false;
        foreach (var (actor, parameters, relation) in recipients)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        slot.TenantId, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(actor.Value).ToString(), slot.Id.Value.ToString(), parameters),
                    cancellationToken).ConfigureAwait(false);
                first = true;
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // Already warned on an earlier sweep: the person has the row.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning("Domain refused the {TemplateKey} notice for class {SlotId}: {Code}. Not retried.", TemplateKey, slot.Id.Value, ex.Message);
            }

            // The push and the row of «Потребує дії» are asked every sweep too, and each is refused as a duplicate once it stands, so a sweep that failed halfway finishes on the next.
            await _push.RequestAsync(
                slot.TenantId, TemplateKey, relation, actor, slot.Id.Value.ToString(), HostPushRequester.WithoutPersonNames(parameters), isRequeue: false,
                slot.ScheduledRange.StartUtc, cancellationToken).ConfigureAwait(false);
            await _createItem.HandleAsync(
                new CreateActionItemCommand(
                    slot.TenantId,
                    // The space's people share ONE row addressed to the space (so the row knows it is the space's and a confidential class shows it no count);
                    // the leader's row is the leader's own.
                    relation == EventRelation.Hosts && slot.TenantId is { } hostSpace
                        ? ActionItemRecipient.ForSpace(hostSpace)
                        : ActionItemRecipient.From(RecipientRef.ForActor(actor.Value)),
                    ActionItemType.LowAttendance,
                    ActionItemSubjectKind.Slot,
                    slot.Id.Value,
                    VisibleFromUtc: now,
                    DeadlineUtc: slot.ScheduledRange.StartUtc,
                    ClassStartsAtUtc: slot.ScheduledRange.StartUtc,
                    Now: now),
                cancellationToken).ConfigureAwait(false);
        }

        return first;
    }
}
