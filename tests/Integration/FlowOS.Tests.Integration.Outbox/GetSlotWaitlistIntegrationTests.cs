using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #3121 — GetSlotWaitlistQuery's whole contract is "who is STILL queued for THIS slot, in order". Both
// halves of that are a real EF Where/OrderBy inside WaitlistRepository.GetQueuedBySlotAsync, and a fake
// repository cannot exercise a database query — so the handler unit test pins the wiring and THIS pins the
// filter, against real Postgres, read back through a context that shares nothing with the one that wrote.
//
// It lives beside the outbox fixture for the same reason WaitlistPromotionThroughTheOutboxTests does: that
// fixture migrates the real BookingDbContext, and "the queue in the real database" is exactly the claim
// only a real database can carry (#2555). The two are independent — this one touches no event log.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class GetSlotWaitlistIntegrationTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly TenantId _tenant = new(Guid.NewGuid());

    public GetSlotWaitlistIntegrationTests(OutboxFixture db) => _db = db;

    private BookingDbContext Context() => new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task Query_ReturnsOnlyStillQueuedEntriesForThatSlot_InPositionOrder()
    {
        var slot = new SlotId(Guid.NewGuid());
        var otherSlot = new SlotId(Guid.NewGuid());

        // Insertion order is deliberately NOT position order: the position-2 entry is added before the
        // position-1 one, so a result that comes back [1, 2] proves the OrderBy actually sorts rather than
        // echoing insertion order. Promoted and Removed entries for the SAME slot must be excluded; a
        // Queued entry for ANOTHER slot must not leak in.
        var queuedSecond = Queued(slot, position: 2);
        var queuedFirst = Queued(slot, position: 1);

        var promoted = Queued(slot, position: 3);
        promoted.TryPromote(membershipValid: true, promotedForBookingId: BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var removed = Queued(slot, position: 4);
        removed.Remove("staff.removed", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var otherSlotQueued = Queued(otherSlot, position: 1);

        await using (var db = Context())
        {
            var repo = new WaitlistRepository(db);
            foreach (var e in new[] { queuedSecond, queuedFirst, promoted, removed, otherSlotQueued })
                await repo.AddAsync(e, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        // A fresh context — nothing shared with the writer, so this is a genuine read-back.
        await using (var db = Context())
        {
            var handler = new GetSlotWaitlistQueryHandler(new WaitlistRepository(db));

            var result = await handler.HandleAsync(new GetSlotWaitlistQuery(_tenant, slot), CancellationToken.None);

            // Exactly the two still-queued entries for this slot, in position order — promoted, removed and
            // the other slot's entry all absent.
            Assert.Equal([queuedFirst.Id.Value, queuedSecond.Id.Value], result.Select(r => r.Id));
            Assert.Equal([1, 2], result.Select(r => r.Position));
            Assert.All(result, r => Assert.Equal(nameof(WaitlistStatus.Queued), r.Status));
        }
    }

    private WaitlistEntry Queued(SlotId slot, int position)
        => WaitlistEntry.Join(
            _tenant, ClientId.New(), slot,
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
}
