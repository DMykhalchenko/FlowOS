// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using SlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

public sealed class NextClassReaderTests
{
    // Far ahead: the slot factory refuses a start in the real past.
    private static readonly DateTimeOffset Now = new(2099, 6, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _student = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = new(Guid.NewGuid());
    private readonly TenantId _space = TenantId.New();
    private readonly Guid _series = Guid.NewGuid();

    private readonly List<ScheduleSlot> _open = [];
    private readonly List<EnrichedBookingDto> _upcoming = [];
    private readonly List<EnrichedBookingDto> _history = [];
    private readonly Dictionary<SlotId, int> _taken = [];
    private readonly List<PractitionerProfile> _profiles = [];
    private PartFulfilment _fulfilment = PartFulfilment.Present;

    private ScheduleSlot _attended;

    public NextClassReaderTests() => _attended = Slot("Attended", Now.AddDays(-2), series: _series, teacher: _teacher);

    [Fact]
    public async Task TheSameSeries_ComesBeforeTheTeacherAndTheSpace()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        Open(Slot("Space", Now.AddDays(1), space: _space));
        Open(Slot("Teacher", Now.AddDays(2), teacher: _teacher));
        var next = Open(Slot("Series", Now.AddDays(5), series: _series));

        var offer = await ReadAsync();

        Assert.Equal(next.Id.Value, offer!.SlotId);
        Assert.Equal(_attended.Id.Value, offer.AfterSlotId);
        Assert.Equal(Now.AddDays(-2).AddHours(1), offer.AfterEndUtc);
    }

    [Fact]
    public async Task WithNoSeriesDate_TheTeacherComesBeforeTheSpace()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        Open(Slot("Space", Now.AddDays(1), space: _space));
        var next = Open(Slot("Teacher elsewhere", Now.AddDays(2), space: TenantId.New(), teacher: _teacher));

        Assert.Equal(next.Id.Value, (await ReadAsync())!.SlotId);
    }

    [Fact]
    public async Task WithNeither_TheSpaceIsOffered_AndAStrangersClassNever()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        Open(Slot("Stranger", Now.AddDays(1), space: TenantId.New()));
        var next = Open(Slot("Space", Now.AddDays(3), space: _space));

        Assert.Equal(next.Id.Value, (await ReadAsync())!.SlotId);

        _open.Remove(next);
        Assert.Null(await ReadAsync());
    }

    [Fact]
    public async Task AClassThePersonLeads_IsNeverOffered()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        var own = Open(Slot("Led by the person", Now.AddDays(1), space: _space, teacher: _student));
        var next = Open(Slot("Space", Now.AddDays(3), space: _space));

        Assert.Equal(next.Id.Value, (await ReadAsync())!.SlotId);

        _open.Remove(next);
        Assert.Null(await ReadAsync());
        Assert.Contains(own, _open);
    }

    [Fact]
    public async Task AfterAConfidentialClass_NothingIsOffered()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        Open(Slot("Series", Now.AddDays(5), series: _series));
        Assert.NotNull(await ReadAsync());

        _attended.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        Assert.Null(await ReadAsync());
    }

    [Fact]
    public async Task AFullDate_IsPassedOver()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        var full = Open(Slot("Full", Now.AddDays(1), series: _series));
        var free = Open(Slot("Free", Now.AddDays(8), series: _series));
        _taken[new SlotId(full.Id.Value)] = 10;

        Assert.Equal(free.Id.Value, (await ReadAsync())!.SlotId);
    }

    [Fact]
    public async Task SomethingBookedAhead_NoOffer()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        Open(Slot("Series", Now.AddDays(5), series: _series));
        Assert.NotNull(await ReadAsync());

        _upcoming.Add(Booking(Guid.NewGuid(), _space.Value, Now.AddDays(20), _teacher));

        Assert.Null(await ReadAsync());
    }

    [Fact]
    public async Task ABookedClassRunningNow_NoOffer()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        Open(Slot("Series", Now.AddDays(5), series: _series));
        _history.Add(Booking(Guid.NewGuid(), _space.Value, Now.AddMinutes(-30), _teacher));

        Assert.Null(await ReadAsync());
    }

    [Fact]
    public async Task OnlyAnAttendedClassOfTheLastFourteenDays_LeadsAnywhere()
    {
        Open(Slot("Series", Now.AddDays(5), series: _series));

        Attend(_attended, Now.AddDays(-15), _teacher);
        Assert.Null(await ReadAsync());

        _history.Clear();
        Attend(_attended, Now.AddDays(-2), _teacher);
        _fulfilment = PartFulfilment.NotFulfilled;
        Assert.Null(await ReadAsync());

        _fulfilment = PartFulfilment.Present;
        Assert.NotNull(await ReadAsync());
    }

    [Fact]
    public async Task ATeachersOwnClassOutsideAnySpace_IsNamedFromTheProfile()
    {
        Attend(_attended, Now.AddDays(-2), _teacher);
        _profiles.Add(PractitionerProfile.Create(_teacher, "Марія Біла"));
        var next = Open(ScheduleSlot.Create(
            null, "At home", new TimeRange(Now.AddDays(4), Now.AddDays(4).AddHours(1)), capacity: 4, discipline: "Hatha", hallId: null,
            ownedBy: SlotOwner.Practitioner(_teacher), format: ClassFormat.Online, meetingLink: "https://example.test/room"));

        var offer = await ReadAsync();

        Assert.Equal(next.Id.Value, offer!.SlotId);
        Assert.Equal("Марія Біла", offer.LeaderName);
    }

    private ScheduleSlot Slot(string title, DateTimeOffset start, TenantId? space = null, Guid? series = null, PlatformActorId? teacher = null)
    {
        return ScheduleSlot.Create(
            space ?? _space, title, new TimeRange(start, start.AddHours(1)), capacity: 10, discipline: "Hatha", HallId.New(),
            recurrenceGroupId: series, eventType: series is null ? ScheduleEventType.Class : ScheduleEventType.Series,
            ownedBy: teacher is { } t ? SlotOwner.Practitioner(t) : null);
    }

    private ScheduleSlot Open(ScheduleSlot slot)
    {
        slot.OpenBooking();
        _open.Add(slot);
        return slot;
    }

    private void Attend(ScheduleSlot slot, DateTimeOffset start, PlatformActorId teacher) =>
        _history.Add(Booking(slot.Id.Value, _space.Value, start, teacher));

    private static EnrichedBookingDto Booking(Guid slotId, Guid tenant, DateTimeOffset start, PlatformActorId teacher) =>
        new(Guid.NewGuid(), tenant, "Простір", slotId, "Class", start, start.AddHours(1), "Confirmed", start, null, null,
            "Марія", teacher.Value);

    private async Task<NextClass?> ReadAsync()
    {
        var bookings = Substitute.For<IStudentBookingClient>();
        bookings.GetUpcomingBookingsAsync(_student, Arg.Any<CancellationToken>()).Returns(_ => _upcoming);
        bookings.GetBookingHistoryAsync(_student, Arg.Any<CancellationToken>()).Returns(_ => _history);

        var attendance = Substitute.For<ISlotAttendanceProjectionClient>();
        attendance.ForSlotsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<IReadOnlyList<Guid>>(1).ToDictionary(
                id => id,
                _ => new SlotAttendanceOutcome(true, new Dictionary<Guid, PartFulfilment> { [TrustSubjectRef.From(_student).Opaque] = _fulfilment })));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(_attended.Id, Arg.Any<CancellationToken>()).Returns(_attended);
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => _open);

        var counts = Substitute.For<IBookingRepository>();
        counts.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(_ => _taken);

        var profiles = Substitute.For<IPractitionerProfileRepository>();
        profiles.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(_ => _profiles);

        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(attendance);
        services.AddSingleton(slots);
        services.AddSingleton(counts);
        services.AddSingleton(profiles);
        services.AddSingleton(Substitute.For<IStudioInstructorRepository>());
        services.AddSingleton<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();

        var reader = new NextClassReader(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new At(Now));
        return await reader.GetAsync(_student, CancellationToken.None);
    }

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
