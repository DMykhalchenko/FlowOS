// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7370 / DEC-233 — hall seats of a hybrid class are counted over in-person bookings only, and the mode can change until the start.
public sealed class AttendanceModeHandlerTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static Task<FlowOS.Modules.Booking.Application.Queries.BookingDto> Book(
        FakeBookingRepository repo, TenantId tenant, SlotId slot, int capacity, ClassFormat format, AttendanceMode? mode)
        => new CreateBookingHandler(repo, clock: new FixedClock(Now)).HandleAsync(
            new CreateBookingCommand(tenant, ClientId.New(), slot, capacity, TenantSuspended: false, BookerIsSlotInstructor: false, Start,
                SlotStatusIsBookingOpen: true, SlotFormat: format, AttendanceMode: mode)
            { Author = BookingAuthor.Person },
            CancellationToken.None);

    [Fact]
    public async Task OnlineBookings_NeverUseUpTheHallsSeats()
    {
        var repo = new FakeBookingRepository();
        var tenant = TenantId.New();
        var slot = SlotId.New();

        await Book(repo, tenant, slot, capacity: 1, ClassFormat.Hybrid, AttendanceMode.Online);
        await Book(repo, tenant, slot, capacity: 1, ClassFormat.Hybrid, AttendanceMode.Online);
        var hall = await Book(repo, tenant, slot, capacity: 1, ClassFormat.Hybrid, AttendanceMode.InPerson);

        Assert.Equal(AttendanceMode.InPerson, hall.AttendanceMode);
        var full = await Assert.ThrowsAsync<InvalidOperationException>(() => Book(repo, tenant, slot, 1, ClassFormat.Hybrid, AttendanceMode.InPerson));
        Assert.Equal("booking.class_is_full", full.Message);
        await Book(repo, tenant, slot, capacity: 1, ClassFormat.Hybrid, AttendanceMode.Online);
    }

    [Fact]
    public async Task AHybridClassRefusesABookingThatDoesNotSayHowItAttends()
    {
        var repo = new FakeBookingRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Book(repo, TenantId.New(), SlotId.New(), 5, ClassFormat.Hybrid, null));

        Assert.Equal("booking.attendance_mode_required", ex.Message);
    }

    [Fact]
    public async Task ChangingToTheHall_ChecksTheSeatAgainstInPersonBookingsOnly()
    {
        var repo = new FakeBookingRepository();
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var online = await Book(repo, tenant, slot, 1, ClassFormat.Hybrid, AttendanceMode.Online);
        await Book(repo, tenant, slot, 1, ClassFormat.Hybrid, AttendanceMode.InPerson);

        var handler = new ChangeAttendanceModeHandler(repo, new FixedClock(Now));
        var full = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ChangeAttendanceModeCommand(tenant, new BookingId(online.Id), slot, AttendanceMode.InPerson, ClassFormat.Hybrid, 1, Start), CancellationToken.None));
        Assert.Equal("booking.class_is_full", full.Message);

        await handler.HandleAsync(
            new ChangeAttendanceModeCommand(tenant, new BookingId(online.Id), slot, AttendanceMode.InPerson, ClassFormat.Hybrid, 2, Start), CancellationToken.None);
        var stored = (await repo.GetBySlotAsync(tenant, slot, CancellationToken.None)).Single(b => b.Id.Value == online.Id);
        Assert.Equal(AttendanceMode.InPerson, stored.AttendanceMode);
    }

    [Fact]
    public async Task ChangingAfterTheStart_IsRefusedWithTheTypedKey()
    {
        var repo = new FakeBookingRepository();
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var booking = await Book(repo, tenant, slot, 5, ClassFormat.Hybrid, AttendanceMode.InPerson);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ChangeAttendanceModeHandler(repo, new FixedClock(Start.AddMinutes(1))).HandleAsync(
            new ChangeAttendanceModeCommand(tenant, new BookingId(booking.Id), slot, AttendanceMode.Online, ClassFormat.Hybrid, 5, Start), CancellationToken.None));

        Assert.Equal("booking.attendance_mode_change_after_start", ex.Message);
    }

    [Fact]
    public async Task ABookingOfAnotherTenantReadsAsAbsent()
    {
        var repo = new FakeBookingRepository();
        var slot = SlotId.New();
        var booking = await Book(repo, TenantId.New(), slot, 5, ClassFormat.Hybrid, AttendanceMode.InPerson);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ChangeAttendanceModeHandler(repo, new FixedClock(Now)).HandleAsync(
            new ChangeAttendanceModeCommand(TenantId.New(), new BookingId(booking.Id), slot, AttendanceMode.Online, ClassFormat.Hybrid, 5, Start), CancellationToken.None));

        Assert.Equal("booking.not_found", ex.Message);
    }
}
