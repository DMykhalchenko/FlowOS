using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #3752 — ListTenantIdsWithBookingOpenSlotAsync replaces GetBookingOpenByTenantIdsAndDateRangeAsync at
// the public-directory listability call site, projecting the same predicate to a tenant-id set instead
// of loading whole aggregates. This pins the swap as EQUIVALENT rather than assumed: for the same
// fixture, the new read's tenant set must equal the set derived from the old read.
public sealed class ListTenantIdsWithBookingOpenSlotAsyncTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly HallId Space = HallId.New();

    private static ScheduleSlot Slot(TenantId tenant, ScheduleSlotStatus status, DateTimeOffset start)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(tenant, "Class", new TimeRange(start, start.AddHours(1)), 5, "Hatha", Space);
        if (status == ScheduleSlotStatus.BookingOpen)
            slot.OpenBooking();
        return slot;
    }

    [Fact]
    public async Task ReturnsSameTenantSet_AsTheOldWholeAggregateRead()
    {
        var repo = new FakeScheduleSlotRepository();

        var open = TenantId.New();
        var draft = TenantId.New();
        var outOfWindow = TenantId.New();
        var notCandidate = TenantId.New();
        var multiSlotOpen = TenantId.New();

        await repo.AddAsync(Slot(open, ScheduleSlotStatus.BookingOpen, Now.AddMinutes(30)), CancellationToken.None);
        await repo.AddAsync(Slot(draft, ScheduleSlotStatus.Draft, Now.AddMinutes(30)), CancellationToken.None);
        await repo.AddAsync(Slot(outOfWindow, ScheduleSlotStatus.BookingOpen, Now.AddDays(200)), CancellationToken.None);
        await repo.AddAsync(Slot(notCandidate, ScheduleSlotStatus.BookingOpen, Now.AddMinutes(30)), CancellationToken.None);
        // Two open slots for the same tenant — must still count once, proving the Distinct projection.
        await repo.AddAsync(Slot(multiSlotOpen, ScheduleSlotStatus.BookingOpen, Now.AddMinutes(10)), CancellationToken.None);
        await repo.AddAsync(Slot(multiSlotOpen, ScheduleSlotStatus.BookingOpen, Now.AddMinutes(50)), CancellationToken.None);

        // notCandidate is excluded from the candidate set itself, not by status/window — proves the
        // candidate filter is honoured, not just the status/date predicate.
        var candidateIds = new List<TenantId> { open, draft, outOfWindow, multiSlotOpen };
        var from = Now;
        var to = Now.AddDays(90);

        var oldPathSet = (await repo.GetBookingOpenByTenantIdsAndDateRangeAsync(candidateIds, from, to, CancellationToken.None))
            .Select(s => s.TenantId!.Value)
            .ToHashSet();
        var newPathSet = await repo.ListTenantIdsWithBookingOpenSlotAsync(candidateIds, from, to, CancellationToken.None);

        Assert.Equal(oldPathSet, newPathSet);
        Assert.Equal(new HashSet<TenantId> { open, multiSlotOpen }, newPathSet);
        Assert.DoesNotContain(notCandidate, newPathSet);
    }

    [Fact]
    public async Task EmptyCandidateSet_ReturnsEmpty_WithoutQuerying()
    {
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(Slot(TenantId.New(), ScheduleSlotStatus.BookingOpen, Now.AddMinutes(30)), CancellationToken.None);

        var result = await repo.ListTenantIdsWithBookingOpenSlotAsync([], Now, Now.AddDays(90), CancellationToken.None);

        Assert.Empty(result);
    }
}
