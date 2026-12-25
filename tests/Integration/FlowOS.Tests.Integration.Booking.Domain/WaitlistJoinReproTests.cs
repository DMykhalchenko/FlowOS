// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Booking.Domain;

// AUD-BOOK-001 — REPRODUCTION, EXPECTED TO FAIL until the finding is fixed (docs/audit/booking-audit.md).
//
// Joining a waitlist is find-then-position-then-insert with no lock and no unique index behind it, while
// the booking path has both (BookingRepository.ExecuteUnderSlotCapacityLockAsync, #6178; the partial
// unique indexes ux_bookings_active_*, #3291). So "one queued entry per client and slot" and "positions
// are the queue order" hold only while joins happen one at a time.
//
// The race is made deterministic rather than left to thread timing (measured: the window between the last
// read and the write is a few milliseconds, and plain parallel tasks hit it in only some runs). Every racer
// is held between its reads and its write until all of them have read, which is an interleaving two real
// requests can produce. The hold has a timeout, so an implementation that serialises joins (a lock, a
// retry) passes through it instead of hanging.
//
// Not skipped and not to be deleted: each test states the invariant the audit says is unprotected. They
// move into the fix PR for the finding, where they must pass.
[Trait("Category", "RequiresContainer")]
[Trait("Reproduction", "AUD-BOOK-001")]
[Collection(BookingPostgresCollection.Name)]
public sealed class WaitlistJoinReproTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const int Racers = 8;

    // Fixed instants, far enough ahead that the handler's own clock (real time) still sees the class as upcoming.
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_waitlist_repro_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ConcurrentJoinsOfOneClient_LeaveExactlyOneQueuedEntry()
    {
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var clientId = ClientId.New();

        var outcomes = await RaceAsync(_ => clientId, tenantId, slotId);

        await using var ctx = new BookingDbContext(Options());
        var queued = await ctx.WaitlistEntries
            .CountAsync(e => e.TenantId == tenantId && e.SlotId == slotId && e.SubjectId == clientId.Value && e.Status == WaitlistStatus.Queued);
        Assert.True(queued == 1, $"queued entries: {queued}; outcomes: {string.Join(" | ", outcomes)}");
    }

    [Fact]
    public async Task ConcurrentJoinsOfDifferentClients_NeverShareAPosition()
    {
        var tenantId = TenantId.New();
        var slotId = SlotId.New();

        var outcomes = await RaceAsync(_ => ClientId.New(), tenantId, slotId);

        await using var ctx = new BookingDbContext(Options());
        var positions = await ctx.WaitlistEntries
            .Where(e => e.TenantId == tenantId && e.SlotId == slotId)
            .Select(e => e.Position)
            .ToListAsync();
        Assert.True(
            positions.Count == positions.Distinct().Count(),
            $"positions: {string.Join(",", positions.Order())}; outcomes: {string.Join(" | ", outcomes)}");
    }

    [Fact]
    public async Task TwoQueuedEntriesForOneClientAndSlot_AreRefusedByTheDatabase()
    {
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var clientId = ClientId.New();

        await using var ctx = new BookingDbContext(Options());
        ctx.WaitlistEntries.Add(Entry(tenantId, slotId, clientId, position: 1));
        ctx.WaitlistEntries.Add(Entry(tenantId, slotId, clientId, position: 2));

        await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
    }

    [Fact]
    public async Task TwoEntriesOfOneSlot_AreRefusedTheSamePositionByTheDatabase()
    {
        var tenantId = TenantId.New();
        var slotId = SlotId.New();

        await using var ctx = new BookingDbContext(Options());
        ctx.WaitlistEntries.Add(Entry(tenantId, slotId, ClientId.New(), position: 1));
        ctx.WaitlistEntries.Add(Entry(tenantId, slotId, ClientId.New(), position: 1));

        await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
    }

    private static WaitlistEntry Entry(TenantId tenantId, SlotId slotId, ClientId clientId, int position) =>
        WaitlistEntry.Join(
            tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: Start, nowUtc: Now, bookerHasActiveBooking: false);

    // A refusal is an acceptable outcome for a racer (a fix may answer the loser with a domain error or a
    // database one); the tests assert what was left in the table. SlotCapacity 0 against zero confirmed
    // bookings is "at capacity", which is all Join needs from the count.
    private async Task<IReadOnlyList<string>> RaceAsync(Func<int, ClientId> clientFor, TenantId tenantId, SlotId slotId)
    {
        // The racers block at the barrier on pool threads (their continuations run there); the pool adds threads
        // slowly past its minimum, which would let only a few of them reach it.
        ThreadPool.SetMinThreads(Racers * 4, Racers * 4);

        using var afterReads = new Barrier(Racers);
        var attempts = Enumerable.Range(0, Racers).Select(i => Task.Factory.StartNew(async () =>
        {
            await using var ctx = new BookingDbContext(Options());
            try
            {
                await new JoinWaitlistHandler(new HoldBeforeWrite(new WaitlistRepository(ctx), afterReads), new BookingRepository(ctx))
                    .HandleAsync(
                        new JoinWaitlistCommand(
                            tenantId, clientFor(i), slotId, SlotCapacity: 0,
                            SlotStartUtc: Start, SlotStatusIsBookingOpen: true,
                            BookerIsSlotInstructor: false),
                        CancellationToken.None);
                return "joined";
            }
            catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
            {
                return ex.Message;
            }
        }, TaskCreationOptions.LongRunning).Unwrap()).ToList();

        return await Task.WhenAll(attempts);
    }

    // Forwards everything; `AddAsync` is the first call after the handler's reads (duplicate check and next
    // position), so holding there reproduces "every request read before any wrote".
    private sealed class HoldBeforeWrite(IWaitlistRepository inner, Barrier afterReads) : IWaitlistRepository
    {
        public Task AddAsync(WaitlistEntry entry, CancellationToken ct)
        {
            afterReads.SignalAndWait(TimeSpan.FromSeconds(1), ct);
            return inner.AddAsync(entry, ct);
        }

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct) => inner.FindAsync(id, tenantId, ct);

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct) => inner.FindQueuedAsync(tenantId, clientId, slotId, ct);

        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct) => inner.FindPromotedForBookingAsync(tenantId, cancelledBookingId, ct);

        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => inner.GetInWindowAsync(tenantId, from, to, ct);

        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct) => inner.GetBySlotIdsAsync(slotIds, ct);

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct) => inner.GetQueuedByClientsAcrossTenantsAsync(clientIds, ct);

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct) => inner.GetExpiredPromotionsAsync(now, ct);

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => inner.GetQueuedBySlotAsync(tenantId, slotId, ct);

        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => inner.CountQueuedForSlotAsync(tenantId, slotId, ct);

        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => inner.GetNextPositionAsync(tenantId, slotId, ct);

        public Task SaveChangesAsync(CancellationToken ct) => inner.SaveChangesAsync(ct);

        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct) => inner.TrySavePromotionAsync(entry, ct);
    }
}
