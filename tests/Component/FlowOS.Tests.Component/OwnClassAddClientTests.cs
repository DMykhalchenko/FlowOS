// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #11577 layer 1 (D52-X43, board EventOwnerSolo) — «+ Додати» of the teacher whose class has NO studio. The cases that matter are the refusals: only the class's own owner is answered, the people offered are
// her OWN students (never the caller, never a hidden or blocked one), a person she did not pick from her list is not booked, and a class that is full, begun, a draft or has a studio is not this door's.
public sealed class OwnClassAddClientTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-2);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Harness
    {
        public PlatformActorId Teacher { get; } = PlatformActorId.New();
        public PlatformActorId Olena { get; } = PlatformActorId.New();
        public PlatformActorId Anna { get; } = PlatformActorId.New();
        public PlatformActorId Hidden { get; } = PlatformActorId.New();
        public PlatformActorId Stranger { get; } = PlatformActorId.New();
        public ScheduleSlot Slot { get; }
        public List<BookingAggregate> Stored { get; } = [];
        public OwnClassAddClient Client { get; }

        public Harness(bool open = true, bool hasStudio = false, int capacity = 10, int alreadyBookedByAnna = 0, DateTimeOffset? clockAt = null, int fillWithStrangers = 0, bool hybrid = false, bool strangersOnline = false)
        {
            Slot = ScheduleSlot.CreateHistoricalFixture(
                hasStudio ? TenantId.New() : null, "Йога в парку", new TimeRange(Start, Start.AddHours(1)), capacity, "Yoga", null, ownedBy: SlotOwner.Practitioner(Teacher),
                format: hybrid ? ClassFormat.Hybrid : ClassFormat.InPerson, meetingLink: hybrid ? "https://meet.example.com/room" : null, location: "Парк Шевченка");
            if (open)
                Slot.OpenBooking(nowUtc: Now);
            var slotId = new SlotId(Slot.Id.Value);

            var existing = new List<BookingAggregate>();
            for (var i = 0; i < alreadyBookedByAnna; i++)
                existing.Add(Booked(Anna, slotId));
            for (var i = 0; i < fillWithStrangers; i++)
                existing.Add(Booked(PlatformActorId.New(), slotId, strangersOnline ? AttendanceMode.Online : AttendanceMode.InPerson, hybrid));

            var repo = Substitute.For<IBookingRepository>();
            repo.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>(existing));
            repo.ExecuteUnderSlotCapacityLockAsync(Arg.Any<SlotId>(), Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
                .Returns(ci => ci.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(ci.Arg<CancellationToken>()));
            repo.HasActiveBookingForSlotByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
                .Returns(ci => existing.Any(b => b.SubjectId == ci.Arg<PlatformActorId>().Value));
            repo.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int> { [slotId] = existing.Count }));
            repo.CountConfirmedInPersonForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int> { [slotId] = existing.Count(b => b.AttendanceMode == AttendanceMode.InPerson) }));
            repo.CountHeldInvitationsForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int>()));
            repo.AddAsync(Arg.Do<BookingAggregate>(b => Stored.Add(b)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(Slot.Id, Arg.Any<CancellationToken>()).Returns(Slot);

            var people = Substitute.For<IPeopleClient>();
            // The two relations of the teacher lens: Anna is a CLIENT she added (and also a student), Olena only a STUDENT — one who booked her class — so the list must read both.
            people.GetTeacherPeopleAsync(Teacher, Arg.Is<PeopleQuery>(q => q.Relation == PeopleRelationFilter.Clients), Arg.Any<CancellationToken>())
                .Returns(new PeoplePageDto([Row(Anna, "Анна Мороз"), Row(Teacher, "Сама вчителька"), Row(Hidden, "Прихована", hidden: true)], 3, default!));
            people.GetTeacherPeopleAsync(Teacher, Arg.Is<PeopleQuery>(q => q.Relation == PeopleRelationFilter.Students), Arg.Any<CancellationToken>())
                .Returns(new PeoplePageDto([Row(Olena, "Олена Коваль"), Row(Anna, "Анна Мороз")], 2, default!));

            var clock = new FixedClock(clockAt ?? Now);
            var services = new ServiceCollection();
            services.AddSingleton(repo);
            services.AddSingleton(slots);
            services.AddSingleton(people);
            services.AddSingleton<TimeProvider>(clock);
            services.AddScoped<GetVenuelessClassRosterHandler>();
            services.AddScoped(_ => new ActorSlotBooker(
                new CreateVenuelessBookingHandler(repo, clock), null!, Substitute.For<IReleaseFlagGate>()));

            Client = new OwnClassAddClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<OwnClassAddClient>.Instance);
        }

        private static BookingAggregate Booked(PlatformActorId person, SlotId slot, AttendanceMode? mode = null, bool hybrid = false)
        {
            var format = hybrid ? ClassFormat.Hybrid : ClassFormat.InPerson;
            var booking = BookingAggregate.CreateForVenuelessEvent(person, slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now, slotFormat: format, attendanceMode: mode);
            booking.Confirm(remainingCapacity: 50, duplicateActiveBooking: false, Now, format);
            return booking;
        }

        private static PersonRowDto Row(PlatformActorId actor, string name, bool hidden = false)
            => new(actor, name, null, default, hidden, false, false, null, null, 3, []);
    }

    [Fact]
    public async Task AnyoneButTheOwner_IsRefused_AndNothingIsBooked()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.Slot.Id.Value, h.Stranger, [h.Olena.Value], CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, result.RefusalCode);
        Assert.Empty(h.Stored);
    }

    [Fact]
    public async Task AnyoneButTheOwner_GetsNoOptions_AndNeverLearnsOfTheOwnersPeople()
    {
        var h = new Harness();

        var options = await h.Client.GetOptionsAsync(h.Slot.Id.Value, h.Stranger, null, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, options.RefusalCode);
        Assert.Empty(options.StudentList);
    }

    [Fact]
    public async Task AClassThatHasAStudio_IsNotThisDoor()
    {
        var h = new Harness(hasStudio: true);

        var refusal = await h.Client.GetRefusalAsync(h.Slot.Id.Value, h.Teacher, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, refusal);
    }

    [Fact]
    public async Task ADraftClass_IsNotThisDoor()
    {
        var h = new Harness(open: false);

        var refusal = await h.Client.GetRefusalAsync(h.Slot.Id.Value, h.Teacher, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, refusal);
    }

    [Fact]
    public async Task AClassThatHasBegun_GivesTheOwnerAReason()
    {
        var h = new Harness(clockAt: Start.AddMinutes(5));

        var refusal = await h.Client.GetRefusalAsync(h.Slot.Id.Value, h.Teacher, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.ClassStarted, refusal);
    }

    [Fact]
    public async Task AFullClass_GivesTheOwnerAReason_NotAnEmptySheet()
    {
        var h = new Harness(capacity: 2, fillWithStrangers: 2);

        var options = await h.Client.GetOptionsAsync(h.Slot.Id.Value, h.Teacher, null, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Booking.ClassIsFull, options.RefusalCode);
    }

    // Review of #11593 — a hybrid class holds only the hall's seats: online attendees take none, so a class whose bookings are all online still has its whole hall to give.
    [Fact]
    public async Task AHybridClassWhoseBookingsAreOnline_StillHasItsWholeHall()
    {
        var h = new Harness(capacity: 2, fillWithStrangers: 2, hybrid: true, strangersOnline: true);

        Assert.Null(await h.Client.GetRefusalAsync(h.Slot.Id.Value, h.Teacher, CancellationToken.None));
        var options = await h.Client.GetOptionsAsync(h.Slot.Id.Value, h.Teacher, null, CancellationToken.None);
        Assert.Equal(2, options.SeatsLeft);
    }

    [Fact]
    public async Task AHybridClassWhoseHallIsFull_IsFull_EvenWithOnlinePeopleOnTop()
    {
        var h = new Harness(capacity: 2, fillWithStrangers: 2, hybrid: true, strangersOnline: false);

        Assert.Equal(DomainErrorCodes.Booking.ClassIsFull, await h.Client.GetRefusalAsync(h.Slot.Id.Value, h.Teacher, CancellationToken.None));
    }

    [Fact]
    public async Task TheOwner_SeesOnlyHerOwnStudents_NotHerselfNorAHiddenOne_WithTheBookedMarked_AndNoPhoneDoor()
    {
        var h = new Harness(alreadyBookedByAnna: 1);

        var options = await h.Client.GetOptionsAsync(h.Slot.Id.Value, h.Teacher, null, CancellationToken.None);

        Assert.Null(options.RefusalCode);
        Assert.Equal(["Анна Мороз", "Олена Коваль"], options.StudentList.Select(s => s.Name));
        Assert.True(options.StudentList.Single(s => s.Name == "Анна Мороз").AlreadyBooked);
        Assert.False(options.StudentList.Single(s => s.Name == "Олена Коваль").AlreadyBooked);
        Assert.Equal(9, options.SeatsLeft);
        Assert.False(options.PhoneAllowed);
        Assert.Equal(string.Empty, options.SpaceName);
    }

    [Fact]
    public async Task TheSearch_FiltersByName_WithinTheOwnersList()
    {
        var h = new Harness();

        var options = await h.Client.GetOptionsAsync(h.Slot.Id.Value, h.Teacher, "олен", CancellationToken.None);

        Assert.Equal(["Олена Коваль"], options.StudentList.Select(s => s.Name));
    }

    [Fact]
    public async Task AddingAStudent_BooksThePersonThemselves_WithNoTenantAndNoClient()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.Slot.Id.Value, h.Teacher, [h.Olena.Value], CancellationToken.None);

        Assert.Null(result.RefusalCode);
        Assert.Equal(1, result.AddedCount);
        var booking = Assert.Single(h.Stored);
        Assert.Equal(BookingSubjectKind.PlatformActor, booking.SubjectKind);
        Assert.Equal(h.Olena.Value, booking.SubjectId);
        Assert.Null(booking.TenantIdOrNull);
    }

    [Fact]
    public async Task APersonNotInTheOwnersList_IsNotBooked_AndTheLineSaysWhy()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.Slot.Id.Value, h.Teacher, [h.Stranger.Value, h.Hidden.Value, h.Teacher.Value], CancellationToken.None);

        Assert.Equal(0, result.AddedCount);
        Assert.All(result.Lines, l => Assert.Equal(DomainErrorCodes.LeaderAdd.StudentNotInList, l.ErrorCode));
        Assert.Empty(h.Stored);
    }

    [Fact]
    public async Task AStudentAlreadyOnTheClass_IsNotBookedTwice()
    {
        var h = new Harness(alreadyBookedByAnna: 1);

        var result = await h.Client.AddStudentsAsync(h.Slot.Id.Value, h.Teacher, [h.Anna.Value, h.Olena.Value], CancellationToken.None);

        Assert.Equal(1, result.AddedCount);
        var duplicate = Assert.Single(result.Lines, l => !l.Added);
        Assert.True(duplicate.AlreadyBooked);
        Assert.Equal(DomainErrorCodes.Booking.DuplicateActiveBooking, duplicate.ErrorCode);
        Assert.Equal(h.Olena.Value, Assert.Single(h.Stored).SubjectId);
    }

    [Fact]
    public async Task NothingChosen_IsRefusedWithAReason()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.Slot.Id.Value, h.Teacher, [], CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NothingChosen, result.RefusalCode);
    }
}
