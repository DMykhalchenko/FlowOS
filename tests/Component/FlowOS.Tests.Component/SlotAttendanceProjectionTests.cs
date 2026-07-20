using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #3110 — the pure derivation behind the feed's past marks, plus the host/teacher count resolver.
public sealed class SlotAttendanceProjectionTests
{
    // ── SlotAttendanceOutcome (the decision logic) ───────────────────────────

    [Fact]
    public void MarkFor_SealedPresent_IsAttended_SealedAbsent_IsMissed()
    {
        var actor = Guid.NewGuid();
        var present = new SlotAttendanceOutcome(true, new Dictionary<Guid, PartFulfilment> { [actor] = PartFulfilment.Present });
        var absent = new SlotAttendanceOutcome(true, new Dictionary<Guid, PartFulfilment> { [actor] = PartFulfilment.NotFulfilled });

        Assert.Equal(ViewerAttendanceMark.Attended, present.MarkFor(actor));
        Assert.Equal(ViewerAttendanceMark.Missed, absent.MarkFor(actor));
    }

    [Fact]
    public void MarkFor_NotSealed_IsUnknown_EvenIfAPartExists()
    {
        // The distinct-case rule: an unsealed occurrence holds no verdict, so it is never a miss.
        var actor = Guid.NewGuid();
        var unsealed = new SlotAttendanceOutcome(false, new Dictionary<Guid, PartFulfilment> { [actor] = PartFulfilment.NotFulfilled });

        Assert.Equal(ViewerAttendanceMark.Unknown, unsealed.MarkFor(actor));
        Assert.Equal(ViewerAttendanceMark.Unknown, SlotAttendanceOutcome.NotSealed.MarkFor(actor));
    }

    [Fact]
    public void MarkFor_ViewerHasNoPart_IsUnknown_NotMissed()
    {
        var sealedForOthers = new SlotAttendanceOutcome(true, new Dictionary<Guid, PartFulfilment> { [Guid.NewGuid()] = PartFulfilment.Present });
        Assert.Equal(ViewerAttendanceMark.Unknown, sealedForOthers.MarkFor(Guid.NewGuid()));
    }

    [Fact]
    public void PresentCount_CountsOnlyPresentStudents_AndOnlyWhenSealed()
    {
        var sealedMixed = new SlotAttendanceOutcome(true, new Dictionary<Guid, PartFulfilment>
        {
            [Guid.NewGuid()] = PartFulfilment.Present,
            [Guid.NewGuid()] = PartFulfilment.Present,
            [Guid.NewGuid()] = PartFulfilment.NotFulfilled,
        });
        Assert.Equal(2, sealedMixed.PresentCount);
        Assert.Null(SlotAttendanceOutcome.NotSealed.PresentCount);
    }

    // ── ResolveAttendedCountsAsync (past-only, sealed-only, per tenant) ───────

    [Fact]
    public async Task ResolveAttendedCounts_CountsPastSealedOnly_ExcludesFutureAndUnsealed()
    {
        var tenant = Guid.NewGuid();
        var pastSealed = Slot(tenant, "Held", DateTimeOffset.UtcNow.AddDays(-1));
        var pastUnsealed = Slot(tenant, "Ended not sealed", DateTimeOffset.UtcNow.AddDays(-1));
        var future = Slot(tenant, "Upcoming", DateTimeOffset.UtcNow.AddDays(1));

        var attendance = new FakeAttendance();
        attendance.SealWithPresent(pastSealed.Id, 3);
        // pastUnsealed left unsealed; future must never be queried at all.

        var counts = await FeedSlotMapper.ResolveAttendedCountsAsync(
            [pastSealed, pastUnsealed, future], attendance, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Equal(3, counts[pastSealed.Id]);
        Assert.False(counts.ContainsKey(pastUnsealed.Id));   // unsealed → no count → «Відбулося»
        Assert.False(counts.ContainsKey(future.Id));         // future is not past
        Assert.DoesNotContain(future.Id, attendance.Queried); // and was never even asked about
    }

    private static FeedSlotDto Slot(Guid tenantId, string title, DateTimeOffset start) =>
        new(Guid.NewGuid(), title, start, start.AddHours(1), tenantId, "Teacher", CapacityTotal: 10);

    private sealed class FakeAttendance : ISlotAttendanceProjectionClient
    {
        private readonly Dictionary<Guid, int> _present = [];
        public List<Guid> Queried { get; } = [];

        public void SealWithPresent(Guid slotId, int present) => _present[slotId] = present;

        public Task<IReadOnlyDictionary<Guid, SlotAttendanceOutcome>> ForSlotsAsync(
            Guid tenantId, IReadOnlyList<Guid> slotIds, CancellationToken cancellationToken)
        {
            Queried.AddRange(slotIds);
            IReadOnlyDictionary<Guid, SlotAttendanceOutcome> map = slotIds.ToDictionary(
                id => id,
                id => _present.TryGetValue(id, out var n)
                    ? new SlotAttendanceOutcome(true, Enumerable.Range(0, n).ToDictionary(_ => Guid.NewGuid(), _ => PartFulfilment.Present))
                    : SlotAttendanceOutcome.NotSealed);
            return Task.FromResult(map);
        }
    }
}
