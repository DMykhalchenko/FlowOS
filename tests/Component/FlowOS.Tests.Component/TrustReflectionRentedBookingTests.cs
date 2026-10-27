// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7480 — the closing form asks "did this person hold a confirmed booking?". A booking of a practitioner's class in a
// rented hall carries the actor itself under the hall's tenant, and reading ClientId on it throws.
public sealed class TrustReflectionRentedBookingTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 9, 0, 0, TimeSpan.Zero);

    private static async Task<bool> Holds(PlatformActorId asker, BookingAggregate booking, Guid slot)
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotAsync(Hall, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([booking]));
        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(Substitute.For<IClientRepository>());
        services.AddScoped<GetSlotBookingsQueryHandler>();
        await using var provider = services.BuildServiceProvider();

        return await TrustReflectionClient.HasConfirmedBookingAsync(
            provider, Hall, new AttendanceSlotId(slot), asker.Value, CancellationToken.None);
    }

    private static BookingAggregate Rented(PlatformActorId student, Guid slot)
    {
        var booking = BookingAggregate.CreateForActorOnTenantSlot(
            student, Hall, new BookingSlotId(slot), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddHours(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    [Fact]
    public async Task TheStudentOfARentedHallBooking_HoldsAConfirmedBooking()
    {
        var student = PlatformActorId.New();
        var slot = Guid.NewGuid();

        Assert.True(await Holds(student, Rented(student, slot), slot));
    }

    [Fact]
    public async Task SomeoneElse_DoesNotHoldAnotherPersonsRentedHallBooking()
    {
        var slot = Guid.NewGuid();

        Assert.False(await Holds(PlatformActorId.New(), Rented(PlatformActorId.New(), slot), slot));
    }
}
