using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #3067 — JoinWaitlistHandler had NO test of any kind before this file, which is how its command could gain
// a required SlotStartUtc and still be exercised by nothing. The domain tests pin the RULE; these pin the
// WIRING, and the two fail differently: a handler that passed `DateTimeOffset.UtcNow` as the slot start, or
// dropped the field, would leave every domain test green and the defect fully intact.
//
// That is not a hypothetical failure mode here — it is the exact shape of the bug being fixed. The rule
// already existed in ScheduleSlot.IsBookableAt; what was missing was any guarantee that the callers used it.
public sealed class JoinWaitlistHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly SlotId Slot = new(Guid.NewGuid());

    [Fact]
    public async Task Join_WhenTheClassHasAlreadyStarted_IsRefused()
    {
        var handler = HandlerOver(confirmedForSlot: 5);
        var now = DateTimeOffset.UtcNow;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, new ClientId(Guid.NewGuid()), Slot, SlotCapacity: 5, SlotStartUtc: now.AddHours(-1),
                SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false),
            CancellationToken.None));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    // #4350 — mirrors Join_WhenTheClassHasAlreadyStarted_IsRefused above: pins the WIRING for
    // SlotStatusIsBookingOpen the same way #3067 pinned it for SlotStartUtc. A handler that dropped the
    // field or hardcoded `true` would leave the domain test green and the defect fully intact.
    [Fact]
    public async Task Join_WhenSlotStatusIsNotBookingOpen_IsRefused()
    {
        var handler = HandlerOver(confirmedForSlot: 5);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, new ClientId(Guid.NewGuid()), Slot, SlotCapacity: 5,
                SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), SlotStatusIsBookingOpen: false, BookerIsSlotInstructor: false),
            CancellationToken.None));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }

    // The handler must pass the COMMAND's slot start, not read a clock of its own. If it substituted
    // UtcNow for the slot start the guard would compare an instant against itself and refuse everything;
    // if it dropped the field it would refuse nothing. This asserts the queue still works.
    [Fact]
    public async Task Join_WhenTheClassIsStillAhead_Queues()
    {
        var handler = HandlerOver(confirmedForSlot: 5);

        var dto = await handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, new ClientId(Guid.NewGuid()), Slot, SlotCapacity: 5,
                SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false),
            CancellationToken.None);

        Assert.Equal(nameof(WaitlistStatus.Queued), dto.Status);
    }

    // #6379 — pins the WIRING the same way #3067/#4350 pin SlotStartUtc/SlotStatusIsBookingOpen above: a
    // handler that dropped BookerIsSlotInstructor or hardcoded it false would leave
    // WaitlistEntryTests.Join_WhenBookerIsSlotInstructor_ThrowsInstructorCannotBookOwnClass green while the
    // defect it guards against stayed fully intact at this layer.
    [Fact]
    public async Task Join_WhenBookerIsSlotInstructor_IsRefused()
    {
        var handler = HandlerOver(confirmedForSlot: 5);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, new ClientId(Guid.NewGuid()), Slot, SlotCapacity: 5,
                SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: true),
            CancellationToken.None));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    // #6767 — pins the WIRING of SlotIsIndividual, as #3067/#4350/#6379 do for their facts: a handler that
    // dropped the field would leave the domain test green while the boundary still queued an individual slot.
    [Fact]
    public async Task Join_WhenTheSlotIsIndividual_IsRefused()
    {
        var handler = HandlerOver(confirmedForSlot: 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, new ClientId(Guid.NewGuid()), Slot, SlotCapacity: 1,
                SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false,
                SlotIsIndividual: true),
            CancellationToken.None));

        Assert.Equal("booking.waitlist_not_offered_for_individual", ex.Message);
    }

    // AUD-BOOK-002 / #8667 — the handler must ask the booking store about the CLIENT'S OWN booking. It asked
    // only for a duplicate queue entry, so a client holding a seat queued for the same full slot.
    [Fact]
    public async Task Join_WhenTheClientAlreadyHoldsAnActiveBookingForTheSlot_IsRefused()
    {
        var holder = new ClientId(Guid.NewGuid());
        var start = new DateTimeOffset(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
        var bookings = new FakeBookingRepository();
        var booking = BookingAggregate.Create(
            Tenant, holder, Slot, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: start, nowUtc: start.AddDays(-1));
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        await bookings.AddAsync(booking, CancellationToken.None);
        var handler = new JoinWaitlistHandler(new FakeJoinWaitlist(), bookings);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, holder, Slot, SlotCapacity: 1,
                SlotStartUtc: start, SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false),
            CancellationToken.None));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    private static JoinWaitlistHandler HandlerOver(int confirmedForSlot)
    {
        var bookings = new FakeBookingRepository();
        for (var i = 0; i < confirmedForSlot; i++)
        {
            var booking = BookingAggregate.Create(
                Tenant, new ClientId(Guid.NewGuid()), Slot,
                tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
            booking.Confirm(remainingCapacity: confirmedForSlot, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
            bookings.AddAsync(booking, CancellationToken.None).GetAwaiter().GetResult();
        }

        return new JoinWaitlistHandler(new FakeJoinWaitlist(), bookings);
    }

    // Minimal: only the three members JoinWaitlistHandler actually calls are implemented. The rest throw,
    // so a future handler change that quietly starts calling one of them fails loudly here rather than
    // passing against a fake that invented an answer.
    private sealed class FakeJoinWaitlist : IWaitlistRepository
    {

        private readonly List<WaitlistEntry> _entries = [];

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct)
            => Task.FromResult<WaitlistEntry?>(null);

        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => Task.FromResult(_entries.Count + 1);

        public Task AddAsync(WaitlistEntry entry, CancellationToken ct)
        {
            _entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
