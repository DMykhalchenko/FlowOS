// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Telegram;

// #4530 — the trigger half of #4504: Scheduling's own events reach a studio's registered announcement
// GROUPS. It lives in the Web layer because it composes two modules (Scheduling's slot facts, Telegram's
// channels) and neither may reference the other (#1904); the mechanism is an IOutboxEventHandler per
// event type, never a SaveChanges override (ADR-0015).
//
// WHAT MAY BE SAID HERE. The parameters dictionary is built from the SLOT and nothing else — a title and
// a start time. There is deliberately no branch, no lookup and no optional field by which a person could
// enter it: TelegramAnnouncementChannel.RegisteredByActorId is on the row this fans out to and is never
// read, and no booking, payment, attendance or client id is in scope of any of these three handlers. The
// enum key (T1) closes the same door on the template side.
//
// The fourth key, OpenPlaceAvailable, has its own file: its trigger is Booking's BookingCancelled, and it
// carries two gates this shape has nowhere to put (BookingCancelledStudioAnnouncementHandler, #4596). It
// reuses the fan-out below unchanged.
public sealed class StudioAnnouncementFanOut
{
    // Culture-INVARIANT on purpose: this dictionary is built before the sender resolves the channel's
    // locale (ITelegramAnnouncementSender.SendAsync does that from the bot config), so a value formatted
    // for one language would be wrong for the other. "03.09 19:00" reads the same in uk and en.
    private const string WhenFormat = "dd.MM HH:mm";

    private readonly IScheduleSlotRepository _slots;
    private readonly ITelegramAnnouncementChannelRepository _channels;
    private readonly ITelegramAnnouncementSender _sender;
    private readonly ITelegramAnnouncementDeduplicationStore _dedup;
    private readonly StudioTime _studioTime;
    private readonly ILogger<StudioAnnouncementFanOut> _logger;

    public StudioAnnouncementFanOut(
        IScheduleSlotRepository slots,
        ITelegramAnnouncementChannelRepository channels,
        ITelegramAnnouncementSender sender,
        ITelegramAnnouncementDeduplicationStore dedup,
        StudioTime studioTime,
        ILogger<StudioAnnouncementFanOut> logger)
    {
        _slots = slots;
        _channels = channels;
        _sender = sender;
        _dedup = dedup;
        _studioTime = studioTime;
        _logger = logger;
    }

    // wasPublished: the event's own answer to "was this class ever visible to a client", for an event
    // that destroys it. Only ClassCancelled has one (Cancel() overwrites Status); null means "read the
    // slot's current status", which is exact for every other trigger.
    public async Task AnnounceAsync(
        TenantId tenantId,
        ScheduleSlotId slotId,
        TelegramAnnouncementTemplateKey templateKey,
        bool? wasPublished,
        Guid outboxMessageId,
        CancellationToken cancellationToken)
    {
        // #6054 — the idempotency key the census (#6019) found missing: an operator requeue (#5987)
        // deliberately replays the same outbox row, and an ordinary at-least-once retry can too. The
        // message id is unique per real event, so a second HandleAsync for the SAME id is always a
        // replay, never a genuinely new edit — that gets its own id and still announces.
        if (await _dedup.WasAnnouncedAsync(outboxMessageId, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Outbox message {OutboxId} was already announced ({TemplateKey}); repeat invocation " +
                "suppressed (requeue-safe)", outboxMessageId, templateKey);
            return;
        }

        var slot = await _slots.FindAsync(slotId, tenantId, cancellationToken).ConfigureAwait(false);

        if (slot is null)
        {
            _logger.LogWarning(
                "Slot {SlotId} of tenant {TenantId} is gone; announcement {TemplateKey} suppressed",
                slotId.Value, tenantId.Value, templateKey);
            return;
        }

        // #6765 — a by-invitation session concerns two people; the studio's group is not told it was
        // scheduled, changed or cancelled.
        if (slot.ByInvitation)
        {
            _logger.LogDebug(
                "Slot {SlotId} is by invitation; announcement {TemplateKey} suppressed", slotId.Value, templateKey);
            return;
        }

        // A DRAFT class has not been published to anyone: announcing it would tell a studio's clients
        // about a class they cannot book and the studio never opened. This is also why ClassScheduled
        // hangs on BookingOpened rather than ScheduleCreated — see that handler. A cancellation answers
        // it from the event instead of the row, because by then the row no longer knows (ClassCancelled
        // .WasBookingOpen) — and «Скасувати» IS offered on a draft in SlotDetail, so this is a path a
        // host takes, not a theoretical one.
        if (!(wasPublished ?? slot.Status != ScheduleSlotStatus.Draft))
        {
            _logger.LogDebug(
                "Slot {SlotId} was never published; announcement {TemplateKey} suppressed", slotId.Value, templateKey);
            return;
        }

        // Nothing that has already happened is news to a room. UpdateDetails deliberately permits editing
        // a class that has already started (unlike UpdateTimeRange, which guards on it) and raises
        // ScheduleUpdated unconditionally, so re-saving last week's class to fix a typo would otherwise
        // broadcast «Заняття змінено» about a class that is over. Cancel() already refuses a started
        // class, so this only ever fires on the two edit/open paths.
        if (slot.ScheduledRange.StartUtc <= DateTimeOffset.UtcNow)
        {
            _logger.LogDebug(
                "Slot {SlotId} has already started; announcement {TemplateKey} suppressed", slotId.Value, templateKey);
            return;
        }

        var activeChannels = (await _channels.ListByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .Where(c => c.Status == TelegramAnnouncementChannelStatus.Active)
            .ToList();

        if (activeChannels.Count == 0)
            return;

        // Recorded BEFORE the send loop, matching StudioAnnouncementHandlerBase's own catch-log-continue
        // contract: a Telegram failure is already swallowed and never retried at this level (#4530), so
        // "we attempted this message" and "we sent it" are the same fact here — a requeue must not
        // re-attempt a message whose first attempt already ran, sent or not.
        await _dedup.MarkAnnouncedAsync(tenantId, outboxMessageId, cancellationToken).ConfigureAwait(false);

        // Exactly the two placeholders TelegramAnnouncementTemplateResolver's four templates use.
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ClassName"] = slot.Title,
            ["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString(WhenFormat, System.Globalization.CultureInfo.InvariantCulture),
        };
        // #6978 — an online class is announced as online; the resolver turns this into the localized word.
        if (slot.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online)
            parameters["Online"] = "1";

        foreach (var channel in activeChannels)
        {
            await _sender
                .SendAsync(tenantId, channel.TelegramChatId, templateKey, parameters, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // #4599 — the batch counterpart to AnnounceAsync: one message for a whole multi-occurrence series,
    // named by its FIRST occurrence, instead of one per occurrence. Narrower than AnnounceAsync's guards
    // in one way — a series is always freshly BookingOpen the moment this fires, never Draft, so there is
    // no "was this ever published" question to ask — but NOT in the other: CreateSlotSeriesHandler's
    // past-start guard only holds at CREATE time, not at DRAIN time. A drain delayed past the first
    // occurrence's start (backlog, restart, requeue) would otherwise announce "starting {When}" about a
    // class already under way, so this keeps AnnounceAsync's already-started check.
    public async Task AnnounceSeriesAsync(
        TenantId tenantId,
        ScheduleSlotId firstSlotId,
        string title,
        DateTimeOffset firstOccurrenceStartUtc,
        int occurrenceCount,
        Guid outboxMessageId,
        CancellationToken cancellationToken)
    {
        // #6054 — same requeue-safety gate as AnnounceAsync, see there for why the message id is the key.
        if (await _dedup.WasAnnouncedAsync(outboxMessageId, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Outbox message {OutboxId} was already announced (series); repeat invocation suppressed " +
                "(requeue-safe)", outboxMessageId);
            return;
        }

        var slot = await _slots.FindAsync(firstSlotId, tenantId, cancellationToken).ConfigureAwait(false);

        if (slot is null)
        {
            _logger.LogWarning(
                "First slot {SlotId} of a series (tenant {TenantId}) is gone; series announcement suppressed",
                firstSlotId.Value, tenantId.Value);
            return;
        }

        if (firstOccurrenceStartUtc <= DateTimeOffset.UtcNow)
        {
            _logger.LogDebug(
                "First slot {SlotId} of a series (tenant {TenantId}) has already started; series announcement suppressed",
                firstSlotId.Value, tenantId.Value);
            return;
        }

        var activeChannels = (await _channels.ListByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .Where(c => c.Status == TelegramAnnouncementChannelStatus.Active)
            .ToList();

        if (activeChannels.Count == 0)
            return;

        await _dedup.MarkAnnouncedAsync(tenantId, outboxMessageId, cancellationToken).ConfigureAwait(false);

        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ClassName"] = title,
            ["When"] = _studioTime.ToDisplay(firstOccurrenceStartUtc).ToString(WhenFormat, System.Globalization.CultureInfo.InvariantCulture),
            ["Count"] = occurrenceCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (slot.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online)
            parameters["Online"] = "1";

        foreach (var channel in activeChannels)
        {
            await _sender
                .SendAsync(tenantId, channel.TelegramChatId, TelegramAnnouncementTemplateKey.SeriesScheduled, parameters, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}

// The three handlers below share one shape, and one rule that is a property of the DRAINER rather than a
// style choice: OutboxDrainer runs every subscriber of a message inside a single try, so an exception here
// skips the remaining subscribers and eventually poisons the message. ClassCancelled and ScheduleUpdated
// already carry calendar-sync subscribers that keep a studio's and a practitioner's Google Calendar
// truthful. A studio's group not hearing about a change is a bad day; a calendar silently going stale
// because an announcement could not be composed is worse. So these catch, log, and let the drain continue,
// and Program.cs registers them AFTER the calendar consumers.
public abstract class StudioAnnouncementHandlerBase : IOutboxEventHandler
{
    private readonly StudioAnnouncementFanOut _fanOut;
    private readonly ILogger _logger;

    protected StudioAnnouncementHandlerBase(StudioAnnouncementFanOut fanOut, ILogger logger)
    {
        _fanOut = fanOut;
        _logger = logger;
    }

    public abstract string EventType { get; }

    protected abstract TelegramAnnouncementTemplateKey TemplateKey { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SlotScopedPayload>(message.Payload);

        // #11648 / DEC-109 — a class with no studio serializes TenantId as JSON null: there is no studio room to
        // announce to, so this is not the unreadable payload reported below.
        if (payload is { TenantId: null, SlotId: not null })
            return;

        // Not a throw-into-our-own-catch: an unreadable payload would then be indistinguishable in the
        // log from a delivered announcement, which is the one failure this consumer must still be able
        // to report distinctly.
        if (payload?.TenantId is null || payload.SlotId is null)
        {
            _logger.LogError(
                "Outbox message {OutboxId} carries no readable TenantId/SlotId; announcement {TemplateKey} " +
                "cannot be composed", message.Id, TemplateKey);
            return;
        }

        try
        {
            await _fanOut.AnnounceAsync(
                new TenantId(payload.TenantId.Value),
                new ScheduleSlotId(payload.SlotId.Value),
                TemplateKey,
                payload.WasBookingOpen,
                message.Id,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A shutdown mid-drain is not a handler failure. Letting it propagate leaves the row for the
            // next drain; logging it as an error and returning would stamp the message handled and lose
            // the announcement for a reason that has nothing to do with it.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Could not announce {TemplateKey} to the studio's Telegram groups for outbox message " +
                "{OutboxId}. Swallowed deliberately: this must not gate the calendar-sync subscribers that " +
                "share this event.",
                TemplateKey, message.Id);
        }
    }

    // Every one of the three events opens with the same two fields. WasBookingOpen exists only on
    // ClassCancelled and deserializes as null for the other two, which is what AnnounceAsync's
    // wasPublished parameter means by null. TenantId/SlotId deserialize as the wrapped Guid records EF's
    // JSON serialization produces for a value-object record struct — the same shape the calendar-sync
    // consumers declare (#4412).
    private sealed record SlotScopedPayload(GuidValue? TenantId, GuidValue? SlotId, bool? WasBookingOpen);

    private sealed record GuidValue(Guid Value);
}

// #4599 — a multi-occurrence series no longer reaches this handler at all: CreateSlotSeriesHandler opens
// every occurrence SILENTLY (ScheduleSlot.OpenBooking(silent: true)) and raises SlotSeriesOpened once
// instead, handled below by SlotSeriesOpenedStudioAnnouncementHandler. This handler now only ever sees a
// BookingOpened from a standalone slot (CreateScheduleSlotCommand, OpenSlotForBookingCommand) or a lone
// series occurrence (count == 1), both of which still announce individually and unchanged.
//
// #4530 — NOT ScheduleCreated. ScheduleSlot.Create leaves the slot Draft and OpenBooking() is a separate
// step (CreateScheduleSlotCommand calls it only when OpenForBooking is set, and SlotDetail.razor offers it
// as its own action), so ScheduleCreated fires for classes the studio has not published. BookingOpened is
// the moment the class becomes something a client can act on, which is what "new class scheduled" claims.
// On the ordinary create-open path both events are raised in the same SaveChanges, so nothing is lost.
public sealed class BookingOpenedStudioAnnouncementHandler : StudioAnnouncementHandlerBase
{
    public BookingOpenedStudioAnnouncementHandler(
        StudioAnnouncementFanOut fanOut, ILogger<BookingOpenedStudioAnnouncementHandler> logger)
        : base(fanOut, logger) { }

    public override string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.BookingOpened).FullName!;

    protected override TelegramAnnouncementTemplateKey TemplateKey => TelegramAnnouncementTemplateKey.ClassScheduled;
}

// Raised by both UpdateTimeRange and UpdateDetails (#4438), which is the right breadth: a relocated class
// and a rescheduled one are equally worth telling a room about. UpdateDetails raises it UNCONDITIONALLY —
// resubmitting an edit form with identical values announces a change that did not happen. The event
// carries no diff, so this consumer cannot tell; #4598 is where that is fixed, at the aggregate.
public sealed class ScheduleUpdatedStudioAnnouncementHandler : StudioAnnouncementHandlerBase
{
    public ScheduleUpdatedStudioAnnouncementHandler(
        StudioAnnouncementFanOut fanOut, ILogger<ScheduleUpdatedStudioAnnouncementHandler> logger)
        : base(fanOut, logger) { }

    public override string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleUpdated).FullName!;

    protected override TelegramAnnouncementTemplateKey TemplateKey => TelegramAnnouncementTemplateKey.ClassChanged;
}

public sealed class ClassCancelledStudioAnnouncementHandler : StudioAnnouncementHandlerBase
{
    public ClassCancelledStudioAnnouncementHandler(
        StudioAnnouncementFanOut fanOut, ILogger<ClassCancelledStudioAnnouncementHandler> logger)
        : base(fanOut, logger) { }

    public override string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    protected override TelegramAnnouncementTemplateKey TemplateKey => TelegramAnnouncementTemplateKey.ClassCancelled;
}

// #4599 — the batch counterpart to the three handlers above: one SlotSeriesOpened per multi-occurrence
// series (never one per occurrence), so it does not share StudioAnnouncementHandlerBase's per-occurrence
// SlotScopedPayload shape or its wasPublished guard (a series is always freshly BookingOpen, never
// Draft) — see AnnounceSeriesAsync for its own already-started guard. Same drain-safety contract as the
// other three: catch, log, let the drain continue.
public sealed class SlotSeriesOpenedStudioAnnouncementHandler : IOutboxEventHandler
{
    private readonly StudioAnnouncementFanOut _fanOut;
    private readonly ILogger<SlotSeriesOpenedStudioAnnouncementHandler> _logger;

    public SlotSeriesOpenedStudioAnnouncementHandler(
        StudioAnnouncementFanOut fanOut, ILogger<SlotSeriesOpenedStudioAnnouncementHandler> logger)
    {
        _fanOut = fanOut;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.SlotSeriesOpened).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SeriesPayload>(message.Payload);

        // #11648 — a studio-less series, see StudioAnnouncementHandlerBase.
        if (payload is { TenantId: null, FirstSlotId: not null, Title: not null, OccurrenceCount: not null })
            return;

        if (payload?.TenantId is null || payload.FirstSlotId is null || payload.Title is null || payload.OccurrenceCount is null)
        {
            _logger.LogError(
                "Outbox message {OutboxId} carries no readable series payload; series announcement cannot be composed",
                message.Id);
            return;
        }

        try
        {
            await _fanOut.AnnounceSeriesAsync(
                new TenantId(payload.TenantId.Value),
                new ScheduleSlotId(payload.FirstSlotId.Value),
                payload.Title,
                payload.FirstOccurrenceStartUtc,
                payload.OccurrenceCount.Value,
                message.Id,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Could not announce a scheduled series to the studio's Telegram groups for outbox message " +
                "{OutboxId}. Swallowed deliberately, matching the other StudioAnnouncementHandlerBase " +
                "handlers: a failure here must never surface as a poisoned message.",
                message.Id);
        }
    }

    private sealed record SeriesPayload(GuidValue? TenantId, GuidValue? FirstSlotId, string? Title, DateTimeOffset FirstOccurrenceStartUtc, int? OccurrenceCount);

    private sealed record GuidValue(Guid Value);
}
