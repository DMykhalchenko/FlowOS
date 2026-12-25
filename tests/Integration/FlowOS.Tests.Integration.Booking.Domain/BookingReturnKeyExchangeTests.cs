// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #9373 — a return key is one-time even under a race: two exchanges that both read the row before either writes must not both get
// the token. Against a real PostgreSQL, because only the database's conditional UPDATE decides the winner.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingReturnKeyExchangeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);
    private const string Sealed = "sealed-token";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_return_key_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<string> AKeyAsync(TimeProvider clock)
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);
        await repository.AddAsync(booking, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        var token = await new IssueBookingPersonalLinkHandler(repository)
            .HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);
        return await new IssueBookingReturnKeyHandler(repository, clock)
            .HandleAsync(new IssueBookingReturnKeyCommand(token, Sealed), CancellationToken.None);
    }

    private async Task<string?> ExchangeAsync(string key, TimeProvider clock, Task gate)
    {
        await gate;
        await using var ctx = new BookingDbContext(Options());
        return await new ExchangeBookingReturnKeyHandler(new BookingRepository(ctx), clock)
            .HandleAsync(new ExchangeBookingReturnKeyCommand(key), CancellationToken.None);
    }

    // DEC-297 / #10532 — the sealed copy the SMS of a paid booking is sent from lives in its own column: it survives a reload and the exchange of the
    // return key (which writes its own columns by a conditional UPDATE), and it is gone once forgotten.
    [Fact]
    public async Task ThePaidLinkSealedToken_SurvivesTheExchange_AndIsGoneOnceForgotten()
    {
        var clock = new FixedClock(Now);
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        string key;
        await using (var ctx = new BookingDbContext(Options()))
        {
            var repository = new BookingRepository(ctx);
            await repository.AddAsync(booking, CancellationToken.None);
            await repository.SaveChangesAsync(CancellationToken.None);
            var token = await new IssueBookingPersonalLinkHandler(repository)
                .HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);
            key = await new IssueBookingReturnKeyHandler(repository, clock)
                .HandleAsync(new IssueBookingReturnKeyCommand(token, Sealed), CancellationToken.None);
        }

        Assert.Equal(Sealed, await StoredCopyAsync(booking));
        Assert.Equal(Sealed, await ExchangeAsync(key, clock, Task.CompletedTask));
        Assert.Equal(Sealed, await StoredCopyAsync(booking));

        await using (var ctx = new BookingDbContext(Options()))
        {
            var repository = new BookingRepository(ctx);
            var found = await repository.FindAsync(booking.Id, booking.TenantId, CancellationToken.None);
            found!.ForgetPaidLinkToken();
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        Assert.Null(await StoredCopyAsync(booking));
    }

    private async Task<string?> StoredCopyAsync(BookingAggregate booking)
    {
        await using var ctx = new BookingDbContext(Options());
        return (await new BookingRepository(ctx).FindAsync(booking.Id, booking.TenantId, CancellationToken.None))!.PaidLinkSealedToken;
    }

    [Fact]
    public async Task TwoParallelExchangesOfOneKey_GiveExactlyOneOfThemTheToken()
    {
        var clock = new FixedClock(Now);
        for (var round = 0; round < 20; round++)
        {
            var key = await AKeyAsync(clock);
            var start = new TaskCompletionSource();

            var attempts = Enumerable.Range(0, 4).Select(_ => Task.Run(() => ExchangeAsync(key, clock, start.Task))).ToArray();
            start.SetResult();
            var results = await Task.WhenAll(attempts);

            Assert.Single(results, r => r is not null);
            Assert.Equal(Sealed, results.Single(r => r is not null));
            Assert.Null(await ExchangeAsync(key, clock, Task.CompletedTask));
        }
    }

    [Fact]
    public async Task AnExpiredKey_GivesNoOneTheToken_AndIsSpent()
    {
        var key = await AKeyAsync(new FixedClock(Now));
        var late = new FixedClock(Now + BookingPersonalLink.ReturnKeyLifetime + TimeSpan.FromSeconds(1));

        Assert.Null(await ExchangeAsync(key, late, Task.CompletedTask));
        Assert.Null(await ExchangeAsync(key, new FixedClock(Now), Task.CompletedTask));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
