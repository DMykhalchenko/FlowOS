// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13737 — what the page of a leader reads: this space's leader, only their classes, and «Проведено» from the closed ones.
public sealed class LeaderCardClientTests
{
    // Wednesday 9 December 2026, 10:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();

    private readonly StudioLeaderDto _leader = new(Guid.NewGuid(), "Остап", null, null, null, false, 1, []);
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly Hall _hall = Hall.Create(Studio, "Камерний зал", 12);

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private LeaderCardClient Client()
    {
        var roster = Substitute.For<IStudioInstructorClient>();
        roster.GetLeadersAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);
        roster.GetLeadersAsync(Studio, Arg.Any<CancellationToken>()).Returns([_leader]);
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Studio, Arg.Any<CancellationToken>()).Returns([_hall]);
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Studio, "Простір Дихання", "dyhannia"));
        return new LeaderCardClient(new ServiceCollection()
            .AddSingleton(roster).AddSingleton(_slots).AddSingleton(_bookings).AddSingleton(_occurrences).AddSingleton(halls).AddSingleton(tenants)
            .AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new At(Now)))
            .BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private ScheduleSlot Slot(DateTimeOffset start, Guid leader, bool open = true)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Віньяса", new TimeRange(start, start.AddHours(1)), 12, "yoga", _hall.Id, new StudioInstructorId(leader));
        if (open)
            slot.OpenBooking(nowUtc: start.AddDays(-1));
        return slot;
    }

    private void Has(IReadOnlyList<ScheduleSlot> past, IReadOnlyList<ScheduleSlot> ahead)
    {
        _slots.GetInWindowAsync(Studio, Arg.Any<DateTimeOffset>(), Now, Arg.Any<CancellationToken>()).Returns(past);
        _slots.GetFutureForInstructorAsync(Studio, new StudioInstructorId(_leader.Id), Now, Arg.Any<CancellationToken>()).Returns(ahead);
    }

    [Fact]
    public async Task ALeaderOfAnotherSpace_IsNotFound_AndNothingElseIsRead()
    {
        Assert.Null(await Client().GetAsync(TenantId.New(), _leader.Id, CancellationToken.None));
        Assert.Empty(_slots.ReceivedCalls());
        Assert.Empty(_bookings.ReceivedCalls());
    }

    [Fact]
    public async Task TheSchedule_StartsOnMonday_AndLed_HoldsOnlyTheClosedClassesOfThisLeader()
    {
        var closed = Slot(Now.AddDays(-2), _leader.Id);
        var unclosed = Slot(Now.AddDays(-1), _leader.Id);
        var lastWeek = Slot(Now.AddDays(-7), _leader.Id);
        var draft = Slot(Now.AddDays(-1).AddHours(2), _leader.Id, open: false);
        var anothers = Slot(Now.AddDays(-1).AddHours(4), Guid.NewGuid());
        var next = Slot(Now.AddDays(1), _leader.Id);
        Has([lastWeek, closed, unclosed, draft, anothers], [next]);
        _bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<SlotId, int> { [new SlotId(next.Id.Value)] = 9 });
        _occurrences.CountPresentStudentsBySlotsAsync(Studio, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, int> { [closed.Id.Value] = 10, [lastWeek.Id.Value] = 7, [anothers.Id.Value] = 3 });

        var card = await Client().GetAsync(Studio, _leader.Id, CancellationToken.None);

        Assert.Equal("Простір Дихання", card!.SpaceName);
        Assert.Equal([closed.Id.Value, unclosed.Id.Value, next.Id.Value], card.Schedule.Select(c => c.SlotId));
        Assert.Equal([(closed.Id.Value, 10), (lastWeek.Id.Value, 7)], card.Led.Select(c => (c.SlotId, c.Came!.Value)));
        Assert.Equal((9, "Камерний зал", 12), (card.Schedule[^1].Booked, card.Schedule[^1].Hall, card.Schedule[^1].Capacity));
        Assert.Null(card.Schedule[1].Came);
        Assert.Null(card.ProfileSlug);
        Assert.Null(card.CollaborationSinceUtc);
    }
}
