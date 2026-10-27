using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #3121 — GetSlotWaitlistQuery wraps IWaitlistRepository.GetQueuedBySlotAsync. These pin the WIRING: that
// the handler asks about the slot it was given and hands back the queue in the order the repository
// returned it. The RULE — that only Status == Queued rows come back, and in position order — lives in the
// repository's LINQ and is proven end-to-end against a real database in the integration suite
// (GetSlotWaitlistIntegrationTests), because a fake cannot exercise an EF Where/OrderBy.
public sealed class GetSlotWaitlistQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly SlotId Slot = new(Guid.NewGuid());

    [Fact]
    public async Task Handle_ReturnsTheQueue_InTheOrderTheRepositoryGaveIt()
    {
        // Repository is asked to return already position-ordered; the handler must not reorder or re-sort.
        var first = Queued(position: 1);
        var second = Queued(position: 2);
        var repo = new FakeSlotWaitlist([first, second]);
        var handler = new GetSlotWaitlistQueryHandler(repo);

        var result = await handler.HandleAsync(new GetSlotWaitlistQuery(Tenant, Slot), CancellationToken.None);

        Assert.Equal([first.Id.Value, second.Id.Value], result.Select(r => r.Id));
        Assert.Equal([1, 2], result.Select(r => r.Position));
        Assert.All(result, r => Assert.Equal(nameof(WaitlistStatus.Queued), r.Status));
    }

    [Fact]
    public async Task Handle_AsksTheRepositoryAboutTheSlotAndTenantItWasGiven()
    {
        var repo = new FakeSlotWaitlist([]);
        var handler = new GetSlotWaitlistQueryHandler(repo);

        await handler.HandleAsync(new GetSlotWaitlistQuery(Tenant, Slot), CancellationToken.None);

        Assert.Equal(Tenant, repo.AskedTenant);
        Assert.Equal(Slot, repo.AskedSlot);
    }

    private static WaitlistEntry Queued(int position)
        => WaitlistEntry.Join(
            Tenant, ClientId.New(), Slot,
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

    // Only the one method the handler calls is implemented; the rest throw so a handler that quietly began
    // calling another read fails loudly here instead of passing against an invented answer.
    private sealed class FakeSlotWaitlist : IWaitlistRepository
    {

        private readonly IReadOnlyList<WaitlistEntry> _queued;
        public TenantId? AskedTenant { get; private set; }
        public SlotId? AskedSlot { get; private set; }

        public FakeSlotWaitlist(IReadOnlyList<WaitlistEntry> queued) => _queued = queued;

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
        {
            AskedTenant = tenantId;
            AskedSlot = slotId;
            return Task.FromResult(_queued);
        }

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task AddAsync(WaitlistEntry entry, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct)
            => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct)
            => throw new NotSupportedException();
        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
