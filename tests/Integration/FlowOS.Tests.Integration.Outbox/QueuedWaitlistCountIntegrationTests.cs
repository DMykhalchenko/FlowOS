// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #5942 — the number on the «Черга» ring cell. Its whole contract is a real EF predicate
// (WaitlistRepository.CountQueuedAsync), and a fake repository cannot exercise one, so this pins it
// against real Postgres for the same reason GetSlotWaitlistIntegrationTests next door does.
//
// Two claims, and the second is the one the ring depends on: the count is STILL-QUEUED entries only —
// counting settled ones would give the badge a digit that only grows, which is the number #3995
// declined — and it never crosses a tenant, because a count is per actor + tenant + role.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class QueuedWaitlistCountIntegrationTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly TenantId _tenant = new(Guid.NewGuid());
    private readonly TenantId _otherStudio = new(Guid.NewGuid());

    public QueuedWaitlistCountIntegrationTests(OutboxFixture db) => _db = db;

    private BookingDbContext Context() => new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task Count_IsStillQueuedEntriesOfThisTenantOnly()
    {
        var slot = new SlotId(Guid.NewGuid());
        var otherSlot = new SlotId(Guid.NewGuid());

        // Two people still waiting, on two different slots — the cell is the whole studio's queue, not
        // one class's, so both count.
        var queuedHere = Queued(_tenant, slot, position: 1);
        var queuedOnAnotherSlot = Queued(_tenant, otherSlot, position: 1);

        // Settled: each has stopped waiting on the studio, so neither is a number that needs anyone.
        var promoted = Queued(_tenant, slot, position: 2);
        promoted.TryPromote(membershipValid: true, promotedForBookingId: BookingId.New());

        var removed = Queued(_tenant, slot, position: 3);
        removed.Remove("staff.removed");

        // Another studio's queue — the control that separates "counts the queue" from "counts rows".
        var otherStudioQueued = Queued(_otherStudio, slot, position: 1);

        await using (var db = Context())
        {
            var repo = new WaitlistRepository(db);
            foreach (var e in new[] { queuedHere, queuedOnAnotherSlot, promoted, removed, otherStudioQueued })
                await repo.AddAsync(e, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var db = Context())
        {
            var handler = new GetQueuedWaitlistCountQueryHandler(new WaitlistRepository(db));

            Assert.Equal(2, await handler.HandleAsync(new GetQueuedWaitlistCountQuery(_tenant), CancellationToken.None));

            // The other studio sees its own one, not this studio's two — and a studio with nothing queued
            // reads 0 rather than inheriting a neighbour's number.
            Assert.Equal(1, await handler.HandleAsync(new GetQueuedWaitlistCountQuery(_otherStudio), CancellationToken.None));
            Assert.Equal(0, await handler.HandleAsync(new GetQueuedWaitlistCountQuery(new TenantId(Guid.NewGuid())), CancellationToken.None));
        }
    }

    private static WaitlistEntry Queued(TenantId tenant, SlotId slot, int position)
        => WaitlistEntry.Join(
            tenant, ClientId.New(), slot,
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
}
