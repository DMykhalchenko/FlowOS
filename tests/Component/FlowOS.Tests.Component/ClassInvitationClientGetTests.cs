// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «ClassInvitationClient.GetAsync», complexity 24, 0 % of it ran): DEC-394 (#9279) — what the STUDENT sees of a teacher's invitation. The invitation belongs to the person it
// names: for anyone else, for one that has run out, for one that is no longer open, or for a class that cannot be read it reads as ABSENT (null), never as a refusal. When it is shown it carries the
// class, the place, the teacher's name and how many seats are taken. The real client runs over doubles of the stores.
public sealed class ClassInvitationClientGetTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expires = Now.AddDays(1);
    private static readonly DateTimeOffset ClassStart = Now.AddDays(2);
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly TenantId Place = TenantId.New();

    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IHallNameLookup _halls = Substitute.For<IHallNameLookup>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private DateTimeOffset _clock = Now;

    private sealed class FixedClock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }

    private ClassInvitationClient Sut()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_bookings).AddSingleton(_slots).AddSingleton(_halls).AddSingleton(_practitioners);
        return new ClassInvitationClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedClock(() => _clock));
    }

    private ScheduleSlot Class(bool withHall = true)
    {
        var slot = ScheduleSlot.Create(Place, "Хатха з Іванною", new TimeRange(ClassStart, ClassStart.AddHours(1)), 10, "Hatha", withHall ? HallId.New() : null);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        return slot;
    }

    private BookingAggregate Invitation(ScheduleSlot slot, PlatformActorId? invited = null)
    {
        var invitation = BookingAggregate.InviteStudent(
            Teacher, invited ?? Student, Place, new BookingSlotId(slot.Id.Value), slotOwnerIsTeacher: true, studentIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now, expiresAtUtc: Expires);
        _bookings.FindInvitationAsync(invitation.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<BookingAggregate?>(invitation));
        return invitation;
    }

    private void TeacherIs(string? name) =>
        _practitioners.GetOwnProfileAsync(Teacher, Arg.Any<CancellationToken>()).Returns(
            name is null ? null : new PractitionerProfileDto(Guid.NewGuid(), Teacher.Value, name, "slug", "Active", [], [], null, null, Now));

    [Fact]
    public async Task AnInvitationThatDoesNotExist_IsAbsent()
    {
        var absent = await Sut().GetAsync(Student, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(absent);
    }

    [Fact]
    public async Task AnInvitationOfSomeoneElse_IsAbsentForThisStudent()
    {
        var slot = Class();
        var invitation = Invitation(slot, invited: PlatformActorId.New());

        Assert.Null(await Sut().GetAsync(Student, invitation.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task AnInvitationThatHasRunOut_IsAbsent()
    {
        var slot = Class();
        var invitation = Invitation(slot);
        _clock = Expires;

        Assert.Null(await Sut().GetAsync(Student, invitation.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task AnInvitationNoLongerOpen_IsAbsent()
    {
        var slot = Class();
        var invitation = Invitation(slot);
        invitation.DeclineInvitation(Now);

        Assert.Null(await Sut().GetAsync(Student, invitation.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task AnInvitationToAClassThatCannotBeRead_IsAbsent()
    {
        var slot = Class();
        var invitation = Invitation(slot);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(null));

        Assert.Null(await Sut().GetAsync(Student, invitation.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task AnOpenInvitation_ShowsTheClassThePlaceTheTeacherAndTheSeatsTaken()
    {
        var slot = Class();
        var invitation = Invitation(slot);
        _halls.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string> { [slot.HallId!.Value.Value] = "Зал «Вітер»" }));
        TeacherIs("Іванна Мельник");
        _bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(new Dictionary<BookingSlotId, int> { [new BookingSlotId(slot.Id.Value)] = 4 }));

        var view = await Sut().GetAsync(Student, invitation.Id.Value, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(invitation.Id.Value, view.BookingId);
        Assert.Equal(slot.Id.Value, view.SlotId);
        Assert.Equal("Хатха з Іванною", view.ClassTitle);
        Assert.Equal(ClassStart, view.StartUtc);
        Assert.Equal("Зал «Вітер»", view.PlaceName);
        Assert.Equal("Іванна Мельник", view.TeacherName);
        Assert.Equal(4, view.SeatsTaken);
        Assert.Equal(10, view.Capacity);
        Assert.Equal(Expires, view.ExpiresAtUtc);
    }

    [Fact]
    public async Task AClassWithNoHall_NoTeacherProfile_AndNoSeatsCounted_IsShownWithEmptyFacts()
    {
        var slot = Class(withHall: false);
        var invitation = Invitation(slot);
        TeacherIs(null);
        _bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(new Dictionary<BookingSlotId, int>()));

        var view = await Sut().GetAsync(Student, invitation.Id.Value, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Null(view.PlaceName);
        Assert.Equal(string.Empty, view.TeacherName);
        Assert.Equal(0, view.SeatsTaken);
        await _halls.DidNotReceiveWithAnyArgs().GetNamesAsync(default!, default);
    }
}
