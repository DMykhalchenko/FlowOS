// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
// Scheduling's events are imported wholesale above and Booking has a same-named neighbourhood; the alias
// says which module's BookingCancelled this file means.
using BookingCancelled = FlowOS.Modules.Booking.Domain.Events.BookingCancelled;

namespace FlowOS.Tests.Component;

// #4530 — the trigger half of #4504. Two properties are load-bearing and are asserted separately from the
// happy path: that a fan-out reaches EVERY active channel and no revoked one, and that nothing naming a
// person can reach the parameters dictionary.
public sealed class StudioAnnouncementHandlersTests
{
    // RELATIVE, not a fixed calendar date. ScheduleSlot.Create refuses a start at or before UtcNow
    // (`schedule.slot_start_in_past`), so a hardcoded instant turns this whole class red on the day it
    // passes — in every gate, for a reason unrelated to anything under test.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset ClassStart =
        new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero).AddDays(7).AddHours(19);

    private static readonly string ExpectedWhen =
        ClassStart.ToString("dd.MM HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private static TimeRange AFutureRange => new(ClassStart, ClassStart.AddHours(1));

    private static OutboxMessage AnOutboxRowFor(object domainEvent) =>
        OutboxMessage.For(null, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), Now);

    private static ScheduleSlot AnOpenSlot(TenantId tenantId, string title = "Ранкова Віньяса")
    {
        var slot = ScheduleSlot.Create(tenantId, title, AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), null);
        slot.OpenBooking();
        return slot;
    }

    // In-memory fake rather than an NSubstitute mock: the dedup tests need real check-then-record STATE
    // across two HandleAsync calls (a mock only records what was called, it does not change what the
    // next WasAnnouncedAsync returns), matching TelegramDeduplicationStore's own DB-backed contract.
    private sealed class FakeTelegramAnnouncementDeduplicationStore : ITelegramAnnouncementDeduplicationStore
    {
        private readonly HashSet<Guid> _announced = [];

        public Task<bool> WasAnnouncedAsync(Guid outboxMessageId, CancellationToken cancellationToken) =>
            Task.FromResult(_announced.Contains(outboxMessageId));

        public Task MarkAnnouncedAsync(TenantId tenantId, Guid outboxMessageId, CancellationToken cancellationToken)
        {
            _announced.Add(outboxMessageId);
            return Task.CompletedTask;
        }
    }

    private static StudioAnnouncementFanOut FanOut(
        TenantId tenantId,
        ScheduleSlot? slot,
        IReadOnlyList<TelegramAnnouncementChannel> channels,
        ITelegramAnnouncementSender sender,
        ITelegramAnnouncementDeduplicationStore? dedup = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), tenantId, Arg.Any<CancellationToken>()).Returns(slot);

        var channelRepo = Substitute.For<ITelegramAnnouncementChannelRepository>();
        channelRepo.ListByTenantAsync(tenantId, Arg.Any<CancellationToken>()).Returns(channels);

        // UTC so {When} is deterministic wherever the suite runs — the studio zone is a display concern,
        // and a test that agreed with Europe/Kyiv would disagree with the CI container.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "UTC" })
            .Build();

        return new StudioAnnouncementFanOut(
            slots, channelRepo, sender, dedup ?? new FakeTelegramAnnouncementDeduplicationStore(),
            new StudioTime(configuration), NullLogger<StudioAnnouncementFanOut>.Instance);
    }

    private static TelegramAnnouncementChannel AnActiveChannel(TenantId tenantId, long chatId) =>
        TelegramAnnouncementChannel.Register(tenantId, chatId, "Studio group", new PlatformActorId(Guid.NewGuid()), Now);

    private static TelegramAnnouncementChannel ARevokedChannel(TenantId tenantId, long chatId)
    {
        var channel = AnActiveChannel(tenantId, chatId);
        channel.Revoke(new PlatformActorId(Guid.NewGuid()), "host removed it", Now);
        return channel;
    }

    [Fact]
    public async Task BookingOpened_FansOutToEveryActiveChannel_AndToNoRevokedOne()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new BookingOpenedStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1), AnActiveChannel(tenantId, -100_2), ARevokedChannel(tenantId, -100_3)], sender),
            NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new BookingOpened(tenantId, slot.Id, Now, 10)), CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.ClassScheduled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
        await sender.Received(1).SendAsync(tenantId, -100_2, TelegramAnnouncementTemplateKey.ClassScheduled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendAsync(tenantId, -100_3, Arg.Any<TelegramAnnouncementTemplateKey>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // #6054 — the idempotency key the census (#6019) found missing. Two HandleAsync calls for the SAME
    // outbox message id simulate an operator requeue (#5987) replaying a message whose first attempt
    // already ran: the second must not post again, whether or not the first attempt actually reached
    // Telegram (this handler's own send failures are swallowed, never retried at this level — #4530).
    [Fact]
    public async Task BookingOpened_RepeatInvocationOfTheSameOutboxMessage_DoesNotSendTwice()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new BookingOpenedStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance);
        var outboxRow = AnOutboxRowFor(new BookingOpened(tenantId, slot.Id, Now, 10));

        await handler.HandleAsync(outboxRow, CancellationToken.None);
        await handler.HandleAsync(outboxRow, CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.ClassScheduled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NoActiveChannel_SendsNothing_AndRaisesNoError()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new BookingOpenedStudioAnnouncementHandler(
            FanOut(tenantId, slot, [ARevokedChannel(tenantId, -100_9)], sender),
            NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new BookingOpened(tenantId, slot.Id, Now, 10)), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // #6978 / DEC-163 rule 4 — an announcement for an ONLINE class carries the Online flag the resolver turns
    // into the localized word, and nothing that is, or could be mistaken for, the meeting link.
    [Fact]
    public async Task AnnouncementForAnOnlineClass_CarriesTheOnlineFlag_AndNoLink()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(
            tenantId, "Ранкова Віньяса", AFutureRange, capacity: 10, discipline: "yoga", hallId: null,
            format: FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online,
            meetingLink: "https://zoom.us/j/123456789");
        slot.OpenBooking();

        var channel = AnActiveChannel(tenantId, -100_1);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var fanOut = FanOut(tenantId, slot, [channel], sender);
        var handler = new BookingOpenedStudioAnnouncementHandler(fanOut, NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(AnOutboxRowFor(new BookingOpened(tenantId, slot.Id, Now, 10)), CancellationToken.None);

        var parameters = (IReadOnlyDictionary<string, string>)sender.ReceivedCalls().Single().GetArguments()[3]!;
        Assert.Equal(["ClassName", "Online", "When"], parameters.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.DoesNotContain(parameters.Values, v => v.Contains("zoom.us", StringComparison.OrdinalIgnoreCase));
    }

    // The privacy invariant of #4504, asserted where it can actually fail: the dictionary this consumer
    // builds. Keys are pinned exactly — an added key is a change someone has to come here and justify —
    // and every person-shaped id in scope is checked against the values, so a future edit that resolves
    // an instructor's name or a registrant's actor id into the bag fails here rather than in a group chat.
    [Theory]
    [InlineData(nameof(BookingOpened))]
    [InlineData(nameof(ScheduleUpdated))]
    [InlineData(nameof(ClassCancelled))]
    public async Task Parameters_CarryTheClassAndNothingThatNamesAPerson(string eventName)
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        var slot = ScheduleSlot.Create(tenantId, "Ранкова Віньяса", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);
        slot.OpenBooking();

        var channel = AnActiveChannel(tenantId, -100_1);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var fanOut = FanOut(tenantId, slot, [channel], sender);

        IOutboxEventHandler handler = eventName switch
        {
            nameof(BookingOpened) => new BookingOpenedStudioAnnouncementHandler(fanOut, NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance),
            nameof(ScheduleUpdated) => new ScheduleUpdatedStudioAnnouncementHandler(fanOut, NullLogger<ScheduleUpdatedStudioAnnouncementHandler>.Instance),
            _ => new ClassCancelledStudioAnnouncementHandler(fanOut, NullLogger<ClassCancelledStudioAnnouncementHandler>.Instance),
        };

        object domainEvent = eventName switch
        {
            nameof(BookingOpened) => new BookingOpened(tenantId, slot.Id, Now, 10),
            nameof(ScheduleUpdated) => new ScheduleUpdated(tenantId, slot.Id, Now, slot.Title, ClassStart, ClassStart.AddHours(1), "Studio A", SlotOwner.Studio(tenantId)),
            _ => new ClassCancelled(tenantId, slot.Id, Now, "host_request", WasBookingOpen: true),
        };

        await handler.HandleAsync(AnOutboxRowFor(domainEvent), CancellationToken.None);

        var parameters = (IReadOnlyDictionary<string, string>)sender.ReceivedCalls().Single().GetArguments()[3]!;

        Assert.Equal(["ClassName", "When"], parameters.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal("Ранкова Віньяса", parameters["ClassName"]);
        Assert.Equal(ExpectedWhen, parameters["When"]);

        string[] personShapedIds =
        [
            instructor.Id.Value.ToString(),
            channel.RegisteredByActorId.Value.ToString(),
            "Instructor Name",
        ];

        Assert.All(
            parameters.Values,
            value => Assert.All(personShapedIds, id => Assert.DoesNotContain(id, value, StringComparison.OrdinalIgnoreCase)));
    }

    // A draft is a class the studio has not published: nothing about it may reach a client-facing group.
    // This is the property that made ClassScheduled hang on BookingOpened rather than ScheduleCreated, and
    // it also covers an edit made to a class before it is opened.
    [Fact]
    public async Task DraftSlot_IsNeverAnnounced()
    {
        var tenantId = TenantId.New();
        var draft = ScheduleSlot.Create(tenantId, "Not published yet", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), null);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new ScheduleUpdatedStudioAnnouncementHandler(
            FanOut(tenantId, draft, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ScheduleUpdatedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new ScheduleUpdated(tenantId, draft.Id, Now, draft.Title, ClassStart, ClassStart.AddHours(1), "Studio A", SlotOwner.Studio(tenantId))),
            CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task ClassCancelled_AnnouncesTheCancellationTemplate()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        slot.Cancel("host_request", Now);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new ClassCancelledStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ClassCancelledStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new ClassCancelled(tenantId, slot.Id, Now, "host_request", WasBookingOpen: true)), CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.ClassCancelled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // #6054 — same requeue simulation as BookingOpened's, on ScheduleUpdated's own template.
    [Fact]
    public async Task ScheduleUpdated_RepeatInvocationOfTheSameOutboxMessage_DoesNotSendTwice()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new ScheduleUpdatedStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ScheduleUpdatedStudioAnnouncementHandler>.Instance);
        var outboxRow = AnOutboxRowFor(new ScheduleUpdated(
            tenantId, slot.Id, Now, slot.Title, ClassStart, ClassStart.AddHours(1), "Studio A", SlotOwner.Studio(tenantId)));

        await handler.HandleAsync(outboxRow, CancellationToken.None);
        await handler.HandleAsync(outboxRow, CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.ClassChanged, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // #6054 — same requeue simulation, on ClassCancelled's own template.
    [Fact]
    public async Task ClassCancelled_RepeatInvocationOfTheSameOutboxMessage_DoesNotSendTwice()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        slot.Cancel("host_request", Now);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new ClassCancelledStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ClassCancelledStudioAnnouncementHandler>.Instance);
        var outboxRow = AnOutboxRowFor(new ClassCancelled(tenantId, slot.Id, Now, "host_request", WasBookingOpen: true));

        await handler.HandleAsync(outboxRow, CancellationToken.None);
        await handler.HandleAsync(outboxRow, CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.ClassCancelled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // OutboxDrainer runs every subscriber of one message inside a single try, so a throw here would skip
    // the calendar-sync consumers that share ClassCancelled and eventually poison the message. Telegram
    // being unreachable must cost the announcement and nothing else.
    [Fact]
    public async Task SenderFailure_IsSwallowed_SoTheDrainReachesTheOtherSubscribers()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        sender
            .SendAsync(Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<TelegramAnnouncementTemplateKey>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("telegram is down")));

        var handler = new ClassCancelledStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ClassCancelledStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new ClassCancelled(tenantId, slot.Id, Now, "host_request", WasBookingOpen: true)), CancellationToken.None);
    }

    [Fact]
    public async Task MissingSlot_SendsNothing_AndRaisesNoError()
    {
        var tenantId = TenantId.New();
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new BookingOpenedStudioAnnouncementHandler(
            FanOut(tenantId, slot: null, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new BookingOpened(tenantId, new ScheduleSlotId(Guid.NewGuid()), Now, 10)), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // The half a status check cannot answer: Cancel() has already overwritten Status, so only the event
    // knows the class was never published. «Скасувати» is offered on a draft in SlotDetail, so this is
    // an ordinary host path, not a corner case.
    [Fact]
    public async Task CancelledDraft_IsNeverAnnounced()
    {
        var tenantId = TenantId.New();
        var draft = ScheduleSlot.Create(tenantId, "Never published", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), null);
        draft.Cancel("host_request", Now);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new ClassCancelledStudioAnnouncementHandler(
            FanOut(tenantId, draft, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ClassCancelledStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new ClassCancelled(tenantId, draft.Id, Now, "host_request", WasBookingOpen: false)),
            CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // UpdateDetails permits editing a class that has already started and raises ScheduleUpdated for it,
    // so without this guard fixing a typo on last week's class broadcasts «Заняття змінено» about a class
    // that is over. CreateHistoricalFixture is the one sanctioned producer of a past-started slot.
    [Fact]
    public async Task StartedClass_IsNeverAnnounced()
    {
        var tenantId = TenantId.New();
        var past = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Already happened", new TimeRange(Now.AddDays(-7), Now.AddDays(-7).AddHours(1)),
            capacity: 10, discipline: "yoga", hallId: HallId.New());
        past.OpenBooking();
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new ScheduleUpdatedStudioAnnouncementHandler(
            FanOut(tenantId, past, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<ScheduleUpdatedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new ScheduleUpdated(tenantId, past.Id, Now, past.Title, past.ScheduledRange.StartUtc, past.ScheduledRange.EndUtc, "Studio A", SlotOwner.Studio(tenantId))),
            CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // #4596 — OpenPlaceAvailable. Its two gates are the decision the task existed to pin, so each is
    // asserted on its own: a cancellation on a class that was NOT full says nothing, and a seat already
    // offered to the waitlist says nothing either.
    private static BookingCancelledStudioAnnouncementHandler FreedSeatHandler(
        TenantId tenantId,
        ScheduleSlot? slot,
        IReadOnlyList<TelegramAnnouncementChannel> channels,
        ITelegramAnnouncementSender sender,
        int confirmedAfterCancellation,
        WaitlistEntry? promotedForThisSeat = null,
        ITelegramAnnouncementDeduplicationStore? dedup = null,
        ILogger<BookingCancelledStudioAnnouncementHandler>? logger = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), tenantId, Arg.Any<CancellationToken>()).Returns(slot);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotAsync(tenantId, Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
            .Returns(confirmedAfterCancellation);

        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.FindPromotedForBookingAsync(tenantId, Arg.Any<BookingId>(), Arg.Any<CancellationToken>())
            .Returns(promotedForThisSeat);

        return new BookingCancelledStudioAnnouncementHandler(
            FanOut(tenantId, slot, channels, sender, dedup),
            new GetClassAvailabilityQueryHandler(slots),
            bookings,
            waitlist,
            new SlotStartLookup(new GetSlotsByIdsQueryHandler(slots), slots),
            logger ?? NullLogger<BookingCancelledStudioAnnouncementHandler>.Instance);
    }

    private static OutboxMessage ACancellationOf(TenantId tenantId, ScheduleSlot slot, BookingId bookingId) =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new BookingCancelled(
                tenantId, bookingId, BookingSubject.OfClient(ClientId.New()), new SlotId(slot.Id.Value), Now, "client_request")),
            Now);

    [Fact]
    public async Task FreedSeat_OnAClassThatWasFull_AnnouncesTheOpenPlaceTemplate()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1), ARevokedChannel(tenantId, -100_3)], sender,
            confirmedAfterCancellation: 9);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.OpenPlaceAvailable, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendAsync(tenantId, -100_3, Arg.Any<TelegramAnnouncementTemplateKey>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // The gate that keeps a client group from becoming a booking log: «Звільнилось місце» claims a place
    // became available, which is only true of a class nobody could get into. Eight of ten booked means a
    // place was available before this cancellation too.
    [Fact]
    public async Task FreedSeat_OnAClassThatWasNotFull_AnnouncesNothing()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 8);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // WaitlistPromotionOnCancellationHandler runs first and may have OFFERED this seat to the queue. A
    // promotion takes no seat, so the count still reads free — announcing it would race a whole room
    // against the one person who was promised it.
    [Fact]
    public async Task FreedSeat_AlreadyOfferedToTheWaitlist_AnnouncesNothing()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var cancelledBooking = BookingId.New();
        var promoted = WaitlistEntry.Join(
            tenantId, ClientId.New(), new SlotId(slot.Id.Value),
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true,
            nextPosition: 1, slotStartUtc: slot.ScheduledRange.StartUtc, nowUtc: Now, bookerHasActiveBooking: false);
        promoted.TryPromote(membershipValid: true, promotedForBookingId: cancelledBooking, Now.AddDays(1), Now);

        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender,
            confirmedAfterCancellation: 9, promotedForThisSeat: promoted);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, cancelledBooking), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // The same privacy invariant as the three #4530 handlers, on the one consumer that actually HOLDS
    // person-shaped ids: the cancelled booking's id and the client's are read to decide WHETHER to speak,
    // and must not reach WHAT is said.
    [Fact]
    public async Task FreedSeat_Parameters_CarryTheClassAndNothingThatNamesAPerson()
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        var slot = ScheduleSlot.Create(tenantId, "Ранкова Віньяса", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);
        slot.OpenBooking();

        var channel = AnActiveChannel(tenantId, -100_1);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var cancelledBooking = BookingId.New();
        var clientId = ClientId.New();
        var handler = FreedSeatHandler(tenantId, slot, [channel], sender, confirmedAfterCancellation: 9);

        await handler.HandleAsync(
            OutboxMessage.For(
                null,
                "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
                JsonSerializer.Serialize(new BookingCancelled(
                    tenantId, cancelledBooking, BookingSubject.OfClient(clientId), new SlotId(slot.Id.Value), Now, "client_request")),
                Now),
            CancellationToken.None);

        var parameters = (IReadOnlyDictionary<string, string>)sender.ReceivedCalls().Single().GetArguments()[3]!;

        Assert.Equal(["ClassName", "When"], parameters.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal("Ранкова Віньяса", parameters["ClassName"]);
        Assert.Equal(ExpectedWhen, parameters["When"]);

        string[] personShapedIds =
        [
            cancelledBooking.Value.ToString(),
            clientId.Value.ToString(),
            instructor.Id.Value.ToString(),
            channel.RegisteredByActorId.Value.ToString(),
            "Instructor Name",
        ];

        Assert.All(
            parameters.Values,
            value => Assert.All(personShapedIds, id => Assert.DoesNotContain(id, value, StringComparison.OrdinalIgnoreCase)));
    }

    // A draft class has no clients to tell, and a class that has already started has no seat worth taking.
    private static ScheduleSlot AnOpenByInvitationSlot(TenantId tenantId)
    {
        var slot = ScheduleSlot.Create(
            tenantId, "Індивідуальне", AFutureRange, capacity: 1, discipline: "yoga", HallId.New(), null,
            eventType: ScheduleEventType.Individual, byInvitation: true);
        slot.OpenBooking();
        return slot;
    }

    // #6765 — a by-invitation session concerns two people, so the studio's group hears nothing about it.
    // The slot is open and in the future, so only the by-invitation guard can be what suppresses it.
    [Fact]
    public async Task ByInvitationSlot_IsNeverAnnounced()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenByInvitationSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new BookingOpenedStudioAnnouncementHandler(
            FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<BookingOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(AnOutboxRowFor(new BookingOpened(tenantId, slot.Id, Now, 1)), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // The one seat of a by-invitation session being freed is not «a place opened» for the room.
    [Fact]
    public async Task FreedSeat_OnAByInvitationSlot_AnnouncesNothing()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenByInvitationSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 0);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // Both guards live in the fan-out; this asserts the freed-seat consumer actually goes through it.
    [Fact]
    public async Task FreedSeat_OnADraftClass_AnnouncesNothing()
    {
        var tenantId = TenantId.New();
        var draft = ScheduleSlot.Create(tenantId, "Not published yet", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), null);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, draft, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 9);

        await handler.HandleAsync(ACancellationOf(tenantId, draft, BookingId.New()), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // BookingCancelled carries the waitlist offer and the refund obligation. Telegram being unreachable
    // must cost the announcement and nothing else — a throw here skips them inside the drainer's one try.
    [Fact]
    public async Task FreedSeat_SenderFailure_IsSwallowed_SoTheDrainReachesTheOtherSubscribers()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        sender
            .SendAsync(Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<TelegramAnnouncementTemplateKey>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("telegram is down")));

        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 9);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);
    }

    // The gate the three #4530 handlers never needed: their Scheduling triggers cannot fire on a class that
    // is already cancelled, and a Booking event can. CancelSlotHandler does not cascade-cancel the bookings
    // on the class it cancels, so an unpaid hold lapsing afterwards raises BookingCancelled for a class
    // that no longer exists — and the fan-out's own guard only asks whether the slot is a DRAFT.
    [Fact]
    public async Task FreedSeat_OnACancelledClass_AnnouncesNothing()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        slot.Cancel("host_request", Now);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 9);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // PINS A KNOWN LIMIT rather than a desired behaviour, so it is found by reading the suite instead of by
    // a studio noticing the silence. Two seats freeing before the drain reaches either message — an
    // ExpireStalePaymentsCommand sweep over one full class — leave both handlers reading the FINAL count
    // (8 of 10), so both refuse. The event carries no "was full before" fact and nothing records one; the
    // choice is under- or over-announcing, and a place that was never free is the message people act on.
    [Fact]
    public async Task FreedSeats_TwoInOneDrain_AnnounceNothing_KnownLimit()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 8);

        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);
        await handler.HandleAsync(ACancellationOf(tenantId, slot, BookingId.New()), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // #6054 — same requeue simulation as the other four handlers, on the one that computes its own gates
    // (availability, waitlist) rather than reading them off StudioAnnouncementFanOut's guards.
    [Fact]
    public async Task FreedSeat_RepeatInvocationOfTheSameOutboxMessage_DoesNotSendTwice()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 9);
        var outboxRow = ACancellationOf(tenantId, slot, BookingId.New());

        await handler.HandleAsync(outboxRow, CancellationToken.None);
        await handler.HandleAsync(outboxRow, CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.OpenPlaceAvailable, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // A malformed payload must not propagate: the drainer would mark the message failed and replay it up to
    // five times, re-running the waitlist and refund subscribers with it — the exact coupling the swallow
    // exists to prevent.
    [Fact]
    public async Task FreedSeat_UnreadablePayload_IsSwallowed_AndSendsNothing()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 9);

        await handler.HandleAsync(
            OutboxMessage.For(null, "FlowOS.Modules.Booking.Domain.Events.BookingCancelled", "{not json", Now),
            CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // #4599 — the batch path: CreateSlotSeriesHandler now raises exactly one SlotSeriesOpened for a
    // multi-occurrence series, and this is the one message that reaches the studio's groups for it.
    [Fact]
    public async Task SlotSeriesOpened_AnnouncesOnceToEveryActiveChannel_WithTheOccurrenceCount()
    {
        var tenantId = TenantId.New();
        var firstSlot = AnOpenSlot(tenantId, "Ранкова Віньяса");
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new SlotSeriesOpenedStudioAnnouncementHandler(
            FanOut(tenantId, firstSlot, [AnActiveChannel(tenantId, -100_1), AnActiveChannel(tenantId, -100_2), ARevokedChannel(tenantId, -100_3)], sender),
            NullLogger<SlotSeriesOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new SlotSeriesOpened(tenantId, Guid.NewGuid(), firstSlot.Id, firstSlot.Title, ClassStart, OccurrenceCount: 4, Now)),
            CancellationToken.None);

        await sender.Received(1).SendAsync(
            tenantId, -100_1, TelegramAnnouncementTemplateKey.SeriesScheduled,
            Arg.Is<IReadOnlyDictionary<string, string>>(p => p["ClassName"] == "Ранкова Віньяса" && p["When"] == ExpectedWhen && p["Count"] == "4"),
            Arg.Any<CancellationToken>());
        await sender.Received(1).SendAsync(tenantId, -100_2, TelegramAnnouncementTemplateKey.SeriesScheduled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendAsync(tenantId, -100_3, Arg.Any<TelegramAnnouncementTemplateKey>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    // #6054 — same requeue simulation as the three StudioAnnouncementHandlerBase handlers, on the batch
    // path (SlotSeriesOpenedStudioAnnouncementHandler does not derive from the shared base).
    [Fact]
    public async Task SlotSeriesOpened_RepeatInvocationOfTheSameOutboxMessage_DoesNotSendTwice()
    {
        var tenantId = TenantId.New();
        var firstSlot = AnOpenSlot(tenantId, "Ранкова Віньяса");
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new SlotSeriesOpenedStudioAnnouncementHandler(
            FanOut(tenantId, firstSlot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<SlotSeriesOpenedStudioAnnouncementHandler>.Instance);
        var outboxRow = AnOutboxRowFor(new SlotSeriesOpened(tenantId, Guid.NewGuid(), firstSlot.Id, firstSlot.Title, ClassStart, OccurrenceCount: 4, Now));

        await handler.HandleAsync(outboxRow, CancellationToken.None);
        await handler.HandleAsync(outboxRow, CancellationToken.None);

        await sender.Received(1).SendAsync(tenantId, -100_1, TelegramAnnouncementTemplateKey.SeriesScheduled, Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SlotSeriesOpened_MissingFirstSlot_SendsNothing_AndRaisesNoError()
    {
        var tenantId = TenantId.New();
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new SlotSeriesOpenedStudioAnnouncementHandler(
            FanOut(tenantId, slot: null, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<SlotSeriesOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new SlotSeriesOpened(tenantId, Guid.NewGuid(), new ScheduleSlotId(Guid.NewGuid()), "Ранкова Віньяса", ClassStart, OccurrenceCount: 4, Now)),
            CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // A drain delayed past the first occurrence's start (backlog, restart, requeue) must not announce
    // "starting {When}" about a series whose first class has already begun — CreateSlotSeriesHandler's
    // past-start guard only holds at CREATE time, not at DRAIN time. Mirrors StartedClass_IsNeverAnnounced
    // for the batch path.
    [Fact]
    public async Task SlotSeriesOpened_FirstOccurrenceAlreadyStarted_IsNeverAnnounced()
    {
        var tenantId = TenantId.New();
        var firstSlot = AnOpenSlot(tenantId, "Ранкова Віньяса");
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var handler = new SlotSeriesOpenedStudioAnnouncementHandler(
            FanOut(tenantId, firstSlot, [AnActiveChannel(tenantId, -100_1)], sender),
            NullLogger<SlotSeriesOpenedStudioAnnouncementHandler>.Instance);

        await handler.HandleAsync(
            AnOutboxRowFor(new SlotSeriesOpened(tenantId, Guid.NewGuid(), firstSlot.Id, firstSlot.Title, Now.AddDays(-7), OccurrenceCount: 4, Now)),
            CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
    }

    // #6311 / DEC-119 — a venue-less booking's cancellation serializes TenantId as JSON null: no studio to
    // announce an open place for. That is the expected shape of one, so it is skipped quietly (not logged as
    // an unreadable payload) and nothing is sent. The event is the REAL one a venue-less booking raises.
    [Fact]
    public async Task FreedSeat_OnAVenuelessCancellation_AnnouncesNothing()
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var logger = Substitute.For<ILogger<BookingCancelledStudioAnnouncementHandler>>();
        var handler = FreedSeatHandler(
            tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender, confirmedAfterCancellation: 9, logger: logger);

        await handler.HandleAsync(
            OutboxMessage.For(
                null,
                "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
                JsonSerializer.Serialize(new BookingCancelled(
                    null, BookingId.New(), BookingSubject.OfActor(PlatformActorId.New()), new SlotId(slot.Id.Value), Now, "slot_owner_cancelled")),
                Now),
            CancellationToken.None);
        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
        // The positive half. Without the guard the payload falls into the unreadable-payload branch, which
        // ALSO sends nothing — so the send assertion alone passes with the guard deleted. What tells the two
        // apart is that a venue-less cancellation is expected, and must not be reported as an error.
        Assert.DoesNotContain(logger.ReceivedCalls(), c =>
            c.GetMethodInfo().Name == nameof(ILogger.Log) && c.GetArguments()[0] is LogLevel.Error);
    }

    // #11648 — a class with no studio (DEC-109) raises these events with TenantId null: there is no studio room to
    // announce to, and the expected shape of one must not be reported as an unreadable payload.
    [Theory]
    [InlineData(nameof(BookingOpened))]
    [InlineData(nameof(ScheduleUpdated))]
    [InlineData(nameof(ClassCancelled))]
    [InlineData(nameof(SlotSeriesOpened))]
    public async Task StudioLessClass_SendsNothing_AndLogsNoError(string eventName)
    {
        var tenantId = TenantId.New();
        var slot = AnOpenSlot(tenantId);
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var (handler, logger) = HandlerFor(eventName, FanOut(tenantId, slot, [AnActiveChannel(tenantId, -100_1)], sender));
        object domainEvent = eventName switch
        {
            nameof(BookingOpened) => new BookingOpened(null, slot.Id, Now, 10),
            nameof(ScheduleUpdated) => new ScheduleUpdated(
                null, slot.Id, Now, slot.Title, ClassStart, ClassStart.AddHours(1), "Studio A", SlotOwner.Practitioner(PlatformActorId.New())),
            nameof(ClassCancelled) => new ClassCancelled(null, slot.Id, Now, "host_request", WasBookingOpen: true),
            _ => new SlotSeriesOpened(null, Guid.NewGuid(), slot.Id, slot.Title, ClassStart, OccurrenceCount: 4, Now),
        };

        await handler.HandleAsync(AnOutboxRowFor(domainEvent), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
        Assert.Equal(0, ErrorsOf(logger));
    }

    [Theory]
    [InlineData(nameof(BookingOpened))]
    [InlineData(nameof(ScheduleUpdated))]
    [InlineData(nameof(ClassCancelled))]
    [InlineData(nameof(SlotSeriesOpened))]
    public async Task PayloadWithNothingReadable_IsStillReportedAsAnError(string eventName)
    {
        var tenantId = TenantId.New();
        var sender = Substitute.For<ITelegramAnnouncementSender>();
        var (handler, logger) = HandlerFor(eventName, FanOut(tenantId, slot: null, [AnActiveChannel(tenantId, -100_1)], sender));

        await handler.HandleAsync(OutboxMessage.For(null, handler.EventType, "{}", Now), CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default, default, default);
        Assert.Equal(1, ErrorsOf(logger));
    }

    private static (IOutboxEventHandler Handler, ILogger Logger) HandlerFor(string eventName, StudioAnnouncementFanOut fanOut)
    {
        switch (eventName)
        {
            case nameof(BookingOpened):
                var opened = Substitute.For<ILogger<BookingOpenedStudioAnnouncementHandler>>();
                return (new BookingOpenedStudioAnnouncementHandler(fanOut, opened), opened);
            case nameof(ScheduleUpdated):
                var updated = Substitute.For<ILogger<ScheduleUpdatedStudioAnnouncementHandler>>();
                return (new ScheduleUpdatedStudioAnnouncementHandler(fanOut, updated), updated);
            case nameof(ClassCancelled):
                var cancelled = Substitute.For<ILogger<ClassCancelledStudioAnnouncementHandler>>();
                return (new ClassCancelledStudioAnnouncementHandler(fanOut, cancelled), cancelled);
            default:
                var series = Substitute.For<ILogger<SlotSeriesOpenedStudioAnnouncementHandler>>();
                return (new SlotSeriesOpenedStudioAnnouncementHandler(fanOut, series), series);
        }
    }

    private static int ErrorsOf(ILogger logger) =>
        logger.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(ILogger.Log) && c.GetArguments()[0] is LogLevel.Error);
}
