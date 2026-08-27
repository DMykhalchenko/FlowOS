// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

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

    private static StudioAnnouncementFanOut FanOut(
        TenantId tenantId,
        ScheduleSlot? slot,
        IReadOnlyList<TelegramAnnouncementChannel> channels,
        ITelegramAnnouncementSender sender)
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
            slots, channelRepo, sender, new StudioTime(configuration),
            NullLogger<StudioAnnouncementFanOut>.Instance);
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
            AnOutboxRowFor(new ScheduleUpdated(tenantId, past.Id, Now, past.Title, past.TimeRange.StartUtc, past.TimeRange.EndUtc, "Studio A", SlotOwner.Studio(tenantId))),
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
}
