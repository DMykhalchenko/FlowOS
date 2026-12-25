// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #8671 (AUD-BOOK-012) — the two database-side guarantees of the booking table that no unit test can reach: the
// partial unique indexes behind the duplicate-booking rule and their translation into the domain's error, and the
// tenant filter every BookingRepository read applies. Against a real PostgreSQL, because a fake repository has
// neither an index nor a WHERE clause.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingRepositoryTenantScopeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_tenant_scope_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private static BookingAggregate ClientBooking(TenantId tenant, ClientId client, SlotId slot) =>
        BookingAggregate.Create(
            tenant, client, slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);

    private static BookingAggregate ConfirmedClientBooking(TenantId tenant, ClientId client, SlotId slot)
    {
        var booking = ClientBooking(tenant, client, slot);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: Now);
        return booking;
    }

    private async Task SaveAsync(params BookingAggregate[] bookings)
    {
        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);
        foreach (var booking in bookings)
            await repository.AddAsync(booking, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ASecondActiveBookingOfTheSameClientAndSlot_InOneTenant_IsRefusedAsADuplicate()
    {
        var tenant = TenantId.New();
        var client = ClientId.New();
        var slot = SlotId.New();
        await SaveAsync(ClientBooking(tenant, client, slot));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SaveAsync(ClientBooking(tenant, client, slot)));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
        Assert.IsType<DbUpdateException>(ex.InnerException);
    }

    [Fact]
    public async Task TheSameClientIdAndSlot_UnderAnotherTenant_IsNotADuplicate()
    {
        var client = ClientId.New();
        var slot = SlotId.New();
        await SaveAsync(ClientBooking(TenantId.New(), client, slot));

        await SaveAsync(ClientBooking(TenantId.New(), client, slot));

        await using var ctx = new BookingDbContext(Options());
        Assert.Equal(2, await ctx.Bookings.CountAsync(b => b.SubjectId == client.Value && b.SlotId == slot));
    }

    [Fact]
    public async Task ARebookingAfterACancellation_IsLegal_BecauseTheIndexIsPartial()
    {
        var tenant = TenantId.New();
        var client = ClientId.New();
        var slot = SlotId.New();
        var first = ConfirmedClientBooking(tenant, client, slot);
        first.CancelBecauseClassCancelled(Now);
        await SaveAsync(first);

        await SaveAsync(ClientBooking(tenant, client, slot));

        await using var ctx = new BookingDbContext(Options());
        Assert.Equal(2, await ctx.Bookings.CountAsync(b => b.SubjectId == client.Value && b.SlotId == slot));
    }

    [Fact]
    public async Task ASecondActiveVenuelessBookingOfTheSameActorAndSlot_IsRefusedAsADuplicate()
    {
        var actor = PlatformActorId.New();
        var slot = SlotId.New();
        BookingAggregate Venueless() => BookingAggregate.CreateForVenuelessEvent(
            actor, slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        await SaveAsync(Venueless());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(Venueless()));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    [Fact]
    public async Task EveryTenantScopedRead_AsAnotherTenant_ReturnsNothing()
    {
        var owner = TenantId.New();
        var stranger = TenantId.New();
        var client = ClientId.New();
        var slot = SlotId.New();
        var booking = ConfirmedClientBooking(owner, client, slot);
        await SaveAsync(booking);

        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);

        Assert.NotNull(await repository.FindAsync(booking.Id, owner, CancellationToken.None));
        Assert.Single(await repository.GetByClientAsync(owner, client, 0, 10, CancellationToken.None));
        Assert.Equal(1, await repository.CountByClientAsync(owner, client, CancellationToken.None));
        Assert.Equal(1, await repository.CountConfirmedByClientAsync(owner, client, CancellationToken.None));
        Assert.Single(await repository.GetConfirmedSlotIdsByClientAsync(owner, client, CancellationToken.None));
        Assert.True(await repository.HasActiveBookingForSlotAsync(owner, client, slot, CancellationToken.None));
        Assert.True(await repository.HasActiveBookingForSlotAsync(owner, BookingSubject.OfClient(client), slot, CancellationToken.None));
        Assert.Equal(1, await repository.CountConfirmedForSlotAsync(owner, slot, CancellationToken.None));
        Assert.Single(await repository.GetBySlotAsync(owner, slot, CancellationToken.None));
        Assert.Single(await repository.GetActiveSlotIdsByClientsAsync(owner, [client], CancellationToken.None));

        Assert.Null(await repository.FindAsync(booking.Id, stranger, CancellationToken.None));
        Assert.Empty(await repository.GetByClientAsync(stranger, client, 0, 10, CancellationToken.None));
        Assert.Equal(0, await repository.CountByClientAsync(stranger, client, CancellationToken.None));
        Assert.Equal(0, await repository.CountConfirmedByClientAsync(stranger, client, CancellationToken.None));
        Assert.Empty(await repository.GetConfirmedSlotIdsByClientAsync(stranger, client, CancellationToken.None));
        Assert.False(await repository.HasActiveBookingForSlotAsync(stranger, client, slot, CancellationToken.None));
        Assert.False(await repository.HasActiveBookingForSlotAsync(stranger, BookingSubject.OfClient(client), slot, CancellationToken.None));
        Assert.Equal(0, await repository.CountConfirmedForSlotAsync(stranger, slot, CancellationToken.None));
        Assert.Empty(await repository.GetBySlotAsync(stranger, slot, CancellationToken.None));
        Assert.Empty(await repository.GetActiveSlotIdsByClientsAsync(stranger, [client], CancellationToken.None));
    }
    // #11449 — a booking's id is a random Guid, so the list of a class (the sign-up list, the roster, a slot's bookings read by the
    // REST endpoint) was in no order a person could name. It is the order the bookings were asked for, oldest first, and the id breaks a
    // tie. The tied rows (four, so a coincidence is 1 in 24) are compared with the database's own order of ids, not with .NET's Guid order, which differs from PostgreSQL's.
    [Fact]
    public async Task GetBySlot_ReturnsTheBookingsOldestRequestFirst_AndTheIdBreaksATie()
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var tied = Now.AddMinutes(20);
        var bookings = new[] { Now.AddMinutes(60), Now.AddMinutes(53), tied, tied, tied, tied, Now.AddMinutes(39), Now.AddMinutes(32) }
            .Select(at =>
            {
                var booking = BookingAggregate.Create(
                    tenant, ClientId.New(), slot, tenantSuspended: false, bookerIsSlotInstructor: false,
                    slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: at);
                booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: at);
                return booking;
            })
            .ToArray();
        await SaveAsync(bookings);

        await using var ctx = new BookingDbContext(Options());
        var found = await new BookingRepository(ctx).GetBySlotAsync(tenant, slot, CancellationToken.None);

        Assert.Equal(bookings.Length, found.Count);
        Assert.Equal(found.Select(b => b.RequestedAtUtc).OrderBy(t => t), found.Select(b => b.RequestedAtUtc));
        var tiedByTheDatabase = await ctx.Bookings.Where(b => b.SlotId == slot && b.RequestedAtUtc == tied).OrderBy(b => b.Id).Select(b => b.Id).ToListAsync();
        Assert.Equal(tiedByTheDatabase, found.Where(b => b.RequestedAtUtc == tied).Select(b => b.Id));
    }

    [Fact]
    public async Task GetBySlotIds_ReturnsTheNewestRequestFirst_AndTheIdBreaksATie()
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var tied = Now.AddMinutes(5);
        var bookings = new[] { Now, tied, tied, tied, tied, Now.AddMinutes(9), Now.AddMinutes(2) }
            .Select(at => BookingAggregate.Create(
                tenant, ClientId.New(), slot, tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: at))
            .ToArray();
        await SaveAsync(bookings);

        await using var ctx = new BookingDbContext(Options());
        var found = await new BookingRepository(ctx).GetBySlotIdsAsync([slot], CancellationToken.None);

        Assert.Equal(bookings.Length, found.Count);
        Assert.Equal(found.Select(b => b.RequestedAtUtc).OrderByDescending(t => t), found.Select(b => b.RequestedAtUtc));
        var tiedByTheDatabase = await ctx.Bookings.Where(b => b.SlotId == slot && b.RequestedAtUtc == tied).OrderByDescending(b => b.Id).Select(b => b.Id).ToListAsync();
        Assert.Equal(tiedByTheDatabase, found.Where(b => b.RequestedAtUtc == tied).Select(b => b.Id));
    }

    // #8670 / DEC-423 — the trial right is held by a LIVE booking and handed back by a cancelled one, whoever cancelled it. The lookup reads only this query, so the whole rule is what it returns.
    [Fact]
    public async Task GetConfirmedSlotIds_ReturnsALiveBooking_AndNotACancelledOne()
    {
        var tenant = TenantId.New();
        var client = ClientId.New();
        var live = SlotId.New();
        var cancelledByStudent = SlotId.New();
        var cancelledWithClass = SlotId.New();
        var cancelledByStudentBooking = ConfirmedClientBooking(tenant, client, cancelledByStudent);
        cancelledByStudentBooking.Cancel(Now, ClassStart, TimeSpan.FromHours(2), "student_request");
        var cancelledWithClassBooking = ConfirmedClientBooking(tenant, client, cancelledWithClass);
        cancelledWithClassBooking.CancelBecauseClassCancelled(Now);
        await SaveAsync(ConfirmedClientBooking(tenant, client, live), cancelledByStudentBooking, cancelledWithClassBooking);

        await using var ctx = new BookingDbContext(Options());
        var ids = await new BookingRepository(ctx).GetConfirmedSlotIdsByClientAsync(tenant, client, CancellationToken.None);

        Assert.Equal([live], ids);
    }

    // #7370 / DEC-233 — the mode is stored by ordinal and the hall's count reads in-person bookings only, over the real column.
    [Fact]
    public async Task AttendanceMode_IsPersistedAndTheHallCountIgnoresOnlineBookings()
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var hall = BookingAggregate.Create(tenant, ClientId.New(), slot, false, false, true, ClassStart, Now, slotFormat: ClassFormat.Hybrid, attendanceMode: AttendanceMode.InPerson);
        var online = BookingAggregate.Create(tenant, ClientId.New(), slot, false, false, true, ClassStart, Now, slotFormat: ClassFormat.Hybrid, attendanceMode: AttendanceMode.Online);
        hall.Confirm(5, false, Now, ClassFormat.Hybrid);
        online.Confirm(0, false, Now, ClassFormat.Hybrid);
        await SaveAsync(hall, online);

        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);

        Assert.Equal(2, await repository.CountConfirmedForSlotAsync(tenant, slot, CancellationToken.None));
        Assert.Equal(1, (await repository.CountConfirmedInPersonForSlotsAsync([slot], CancellationToken.None))[slot]);
        Assert.Equal(AttendanceMode.Online, (await repository.FindAsync(online.Id, tenant, CancellationToken.None))!.AttendanceMode);
        Assert.Equal(1, await ctx.Database.SqlQuery<int>($"select attendance_mode as \"Value\" from booking.bookings where id = {online.Id.Value}").SingleAsync());
    }

    // #9907 — the bookings admitted on one membership are read per tenant: another studio's id for the same membership answers nothing.
    [Fact]
    public async Task GetByMembership_ReturnsOnlyTheBookingsOfThatMembershipInThatTenant()
    {
        var tenant = TenantId.New();
        var membership = Guid.NewGuid();
        var onIt = BookingAggregate.Create(tenant, ClientId.New(), SlotId.New(), false, false, true, ClassStart, Now, membershipId: membership);
        var onAnother = BookingAggregate.Create(tenant, ClientId.New(), SlotId.New(), false, false, true, ClassStart, Now, membershipId: Guid.NewGuid());
        var payPerClass = ClientBooking(tenant, ClientId.New(), SlotId.New());
        await SaveAsync(onIt, onAnother, payPerClass);

        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);

        Assert.Equal([onIt.Id], (await repository.GetByMembershipAsync(tenant, membership, CancellationToken.None)).Select(b => b.Id));
        Assert.Empty(await repository.GetByMembershipAsync(TenantId.New(), membership, CancellationToken.None));
    }
}
