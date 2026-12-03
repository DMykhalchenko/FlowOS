// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12056 — the pay-link sheet asks what a person's booking of a class still owes. The ask must only read: a class picked and a person picked
// must not book them (ResolveSubjectAsync does) or stamp a payment request (RequestAsync does).
public sealed class PayLinkClientOwedTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid SlotId = Guid.NewGuid();
    private static readonly Guid ClientId = Guid.NewGuid();
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly DateTimeOffset At = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly IScheduleAdminClient _schedule = Substitute.For<IScheduleAdminClient>();
    private readonly IBookingAdminClient _booking = Substitute.For<IBookingAdminClient>();
    private readonly IAttendanceAdminClient _attendance = Substitute.For<IAttendanceAdminClient>();
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly IWalkInPaymentClient _walkIns = Substitute.For<IWalkInPaymentClient>();
    private readonly PayLinkClient _client;

    public PayLinkClientOwedTests()
    {
        var classes = new ClassCheckoutClient(_schedule, _booking, _attendance, _crm, TimeProvider.System, Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>());
        _client = new PayLinkClient(Substitute.For<IPaymentAdminClient>(), classes, _walkIns, Substitute.For<IPublicOrigin>(), TimeProvider.System);
    }

    private void Bookings(params BookingDto[] bookings) =>
        _booking.GetSlotBookingsAsync(Tenant, SlotId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BookingDto>>(bookings));

    private static BookingDto Booking(Guid id, Guid clientId, string status) =>
        new(id, BookingSubjectKind.Client, clientId, SlotId, status, At, At, null, null);

    [Fact]
    public async Task AConfirmedBooking_OwesWhatItsOrderStillOwes()
    {
        var bookingId = Guid.NewGuid();
        Bookings(Booking(bookingId, ClientId, "Confirmed"));
        _walkIns.GetOutstandingAsync(SlotId, ClassPaymentSubject.Booking(bookingId), Actor, Arg.Any<CancellationToken>()).Returns(30000L);

        var owed = await _client.GetOwedForClassAsync(Tenant, Actor, ClientId, SlotId, CancellationToken.None);

        Assert.Equal(30000L, owed);
    }

    [Theory]
    [InlineData(false, "Confirmed")] // another person's booking
    [InlineData(true, "Cancelled")]  // their own, cancelled
    public async Task WithNoConfirmedBookingOfTheirs_NothingIsOwed_AndNothingIsBookedOrRequested(bool own, string status)
    {
        Bookings(Booking(Guid.NewGuid(), own ? ClientId : Guid.NewGuid(), status));

        var owed = await _client.GetOwedForClassAsync(Tenant, Actor, ClientId, SlotId, CancellationToken.None);

        Assert.Null(owed);
        await _walkIns.DidNotReceiveWithAnyArgs().GetOutstandingAsync(default, default, default, default);
        await _walkIns.DidNotReceiveWithAnyArgs().RequestAsync(default, default, default, default);
        await _booking.DidNotReceiveWithAnyArgs().CreateBookingAsync(default, default, default, default, default);
        await _attendance.DidNotReceiveWithAnyArgs().AddWalkInAsync(default, default, default, default, default);
    }
}
