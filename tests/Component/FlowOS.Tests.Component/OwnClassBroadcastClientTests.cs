// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Conversations;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #11577 layer 2 (D52-X43) — «Розсилка» of the teacher's own class that has NO studio: she writes as herself, one personal conversation per CONFIRMED booked person. The cases that matter are who is
// asked (only the owner of a live class with no studio — everyone else, and a class that has a studio, a draft and a cancelled one, are the same NotFound), who is written to (a requested or a
// cancelled booking holds no seat), and that a person Conversations refuses is counted, not named, and does not stop the rest.
public sealed class OwnClassBroadcastClientTests
{
    private static readonly DateTimeOffset Start = new(2099, 3, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Harness
    {
        public PlatformActorId Teacher { get; } = PlatformActorId.New();
        public PlatformActorId Anna { get; } = PlatformActorId.New();
        public PlatformActorId Olha { get; } = PlatformActorId.New();
        public PlatformActorId Requested { get; } = PlatformActorId.New();
        public PlatformActorId NoBasis { get; } = PlatformActorId.New();
        public ScheduleSlot Slot { get; }
        public List<Conversation> StartedConversations { get; } = [];
        public List<Message> Messages { get; } = [];
        public OwnClassBroadcastClient Client { get; }

        public Harness(bool hasStudio = false, bool open = true, bool cancelled = false)
        {
            Slot = ScheduleSlot.CreateHistoricalFixture(
                hasStudio ? TenantId.New() : null, "Йога в парку", new Modules.Scheduling.Domain.ValueObjects.TimeRange(Start, Start.AddHours(1)), 10, "Yoga", null, ownedBy: SlotOwner.Practitioner(Teacher));
            if (open)
                Slot.OpenBooking(nowUtc: Now);
            if (cancelled)
                Slot.Cancel("test", Now);
            var slotId = new BookingSlotId(Slot.Id.Value);

            var bookings = new List<BookingAggregate> { Confirmed(Olha, slotId), Confirmed(Anna, slotId), Confirmed(NoBasis, slotId), Requested_(slotId) };
            var bookingRepo = Substitute.For<IBookingRepository>();
            bookingRepo.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>(bookings));

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(Slot.Id, Arg.Any<CancellationToken>()).Returns(Slot);

            var students = Substitute.For<IStudentClient>();
            students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call => new StudentProfileDto(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, NameOf(call.ArgAt<PlatformActorId>(0)), "Active", [], false, null, Now));

            var conversations = Substitute.For<IConversationRepository>();
            conversations.AddAsync(Arg.Do<Conversation>(c => StartedConversations.Add(c)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            conversations.AddMessageAsync(Arg.Do<Message>(m => Messages.Add(m)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

            var platform = Substitute.For<IPlatformWriteBasis>();
            platform.GetAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call => call.ArgAt<PlatformActorId>(1) == NoBasis || call.ArgAt<PlatformActorId>(0) == NoBasis ? ChannelState.None : ChannelState.Open);

            var services = new ServiceCollection();
            services.AddSingleton(bookingRepo);
            services.AddSingleton(slots);
            services.AddSingleton(students);
            services.AddSingleton(conversations);
            services.AddScoped<GetVenuelessClassRosterHandler>();
            services.AddScoped(_ => new SendMessageHandler(
                conversations, new PartyAccess(Substitute.For<ISpaceAuthority>()), new WriteBasisPolicy(platform, Substitute.For<ITenantWriteBasis>()), new FixedClock()));

            Client = new OwnClassBroadcastClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
        }

        private string NameOf(PlatformActorId actor) =>
            actor == Anna ? "Анна Мороз" : actor == Olha ? "Ольга Бондар" : actor == NoBasis ? "Без каналу" : "Хтось";

        private static BookingAggregate Confirmed(PlatformActorId person, BookingSlotId slot)
        {
            var booking = BookingAggregate.CreateForVenuelessEvent(person, slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            return booking;
        }

        // A booking that was asked for and holds no seat yet.
        private BookingAggregate Requested_(BookingSlotId slot) =>
            BookingAggregate.CreateForVenuelessEvent(Requested, slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
    }

    [Fact]
    public async Task AnyoneButTheOwner_IsNotFound_AndNobodyIsWrittenTo()
    {
        var h = new Harness();

        var preview = await h.Client.PreviewAsync(PlatformActorId.New().Value, h.Slot.Id.Value, CancellationToken.None);
        var send = await h.Client.SendAsync(PlatformActorId.New().Value, h.Slot.Id.Value, "Привіт", CancellationToken.None);

        Assert.Equal(ConversationsResultKind.NotFound, preview.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, send.Kind);
        Assert.Empty(h.Messages);
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public async Task AClassThatHasAStudio_ADraft_AndACancelledOne_AreNotThisDoor(bool hasStudio, bool open, bool cancelled)
    {
        var h = new Harness(hasStudio, open, cancelled);

        var preview = await h.Client.PreviewAsync(h.Teacher.Value, h.Slot.Id.Value, CancellationToken.None);

        Assert.Equal(ConversationsResultKind.NotFound, preview.Kind);
    }

    [Fact]
    public async Task ThePreview_ListsOnlyConfirmedPeople_ByName_AndCountsNobodyWithoutAnAccount()
    {
        var h = new Harness();

        var preview = await h.Client.PreviewAsync(h.Teacher.Value, h.Slot.Id.Value, CancellationToken.None);

        Assert.Equal(ConversationsResultKind.Success, preview.Kind);
        Assert.Equal(["Анна Мороз", "Без каналу", "Ольга Бондар"], preview.Value!.Recipients.Select(r => r.Name));
        Assert.Equal(3, preview.Value.WithAccount);
        Assert.Equal(0, preview.Value.WithoutAccount);
        Assert.DoesNotContain(preview.Value.Recipients, r => r.ActorId == h.Requested.Value);
    }

    [Fact]
    public async Task TheSend_WritesAsTheTeacherHerself_ToEachConfirmedPerson_AboutTheClass_AndCountsWhoCouldNotBeReached()
    {
        var h = new Harness();

        var result = await h.Client.SendAsync(h.Teacher.Value, h.Slot.Id.Value, "Завтра беремо килимки", CancellationToken.None);

        Assert.Equal(ConversationsResultKind.Success, result.Kind);
        Assert.Equal(2, result.Value!.Sent);
        Assert.Equal([DomainErrorCodes.Conversations.NoBasis], result.Value.Refused);
        Assert.Equal(2, h.Messages.Count);
        Assert.All(h.Messages, m =>
        {
            Assert.Equal(h.Teacher, m.Author);
            Assert.Equal("Завтра беремо килимки", m.Text);
            Assert.Equal(h.Slot.Id.Value, m.ContextId);
        });
        Assert.All(h.StartedConversations, c => Assert.Contains(FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(h.Teacher), new[] { c.PartyA, c.PartyB }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task AnEmptyText_IsRefusedOnce_BeforeAnybodyIsWrittenTo(string? text)
    {
        var h = new Harness();

        var result = await h.Client.SendAsync(h.Teacher.Value, h.Slot.Id.Value, text, CancellationToken.None);

        Assert.Equal(ConversationsResultKind.Refused, result.Kind);
        Assert.Empty(h.Messages);
    }
}
