using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #3086 — the Telegram cancel path's window-closed branch matched a string NOTHING throws
// ("booking.cancellation_window_closed"), while Booking.Cancel throws
// "booking.cancellation_window_expired". The specific branch was dead, so the #2708 generic catch
// answered every window-closed cancel with Refused — the user was told the request was refused, never
// why. This test drives the REAL adapter (not the handler, which #3086's sibling test stubs the port on)
// so it exercises the actual catch filter: revert the fix and it goes red with Refused.
public sealed class TelegramBookingAdapterTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task CancelBooking_WindowClosed_ReportsTheSpecificRefusal_NotGeneric()
    {
        var bookingId = Guid.NewGuid();

        // A booking whose class has already begun (start = now): with the adapter's 24h cancellation
        // window, the deadline (start − 24h) is in the past, so Booking.Cancel refuses with
        // cancellation_window_expired — the exact refusal this branch exists to name.
        var booking = Booking.Create(
            Tenant,
            new BookingClientId(Guid.NewGuid()),
            new BookingSlotId(Guid.NewGuid()),
            tenantSuspended: false,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow,
            nowUtc: DateTimeOffset.UtcNow.AddHours(-1));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(booking);

        // No slot on file → the adapter falls back to classStartUtc = now, which is itself past-deadline
        // for any positive window. The substitute returns null by default.
        var slotRepo = Substitute.For<IScheduleSlotRepository>();

        // #5621 — the window is now asked of the studio's own setting rather than a shared constant;
        // 24h keeps this test's own boundary (see the comment above) unchanged.
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.GetCancellationWindowHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(24);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!,
            cancelBooking: new CancelBookingHandler(bookingRepo),
            getClientBookings: null!,
            bookingRepository: bookingRepo,
            slotRepository: slotRepo,
            clients: null!,
            resolveClient: null!,
            isSlotInstructor: null!,
            users: null!,
            students: null!,
            practitioners: null!,
            usableMembership: null!,
            tenantStatus: tenantStatus,
            checkout: null!,
            configuration: null!);

        var result = await adapter.CancelBookingAsync(Tenant, bookingId, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.CancellationWindowClosed, result.Outcome);
    }
}
