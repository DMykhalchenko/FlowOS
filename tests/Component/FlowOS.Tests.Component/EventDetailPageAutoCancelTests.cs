// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #13513 (boards EventStudentUnpaidAutoCancel, EventStudentBookedAutoCancel): a booked student is told when a class with too few bookings is cancelled.
public sealed partial class EventDetailPageTests
{
    private const string AutoCancelStart = "The class goes ahead if at least 3 people book.";

    private Guid UseAutoCancelClass(BookingPaymentState? payment, DateTimeOffset check)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingMinBookingsCancel));
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000,
                AutoCancelMin: 3, AutoCancelCheckUtc: check),
            myBooking: Guid.NewGuid(),
            paymentState: payment);
        UseTransfer([]);
        return id;
    }

    [Fact]
    public void BookedStudentWhoOwes_OnAClassThatMayBeCancelled_ReadsTheConditionUnderThePayBy()
    {
        var id = UseAutoCancelClass(
            new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true, Mark: BookingPaymentMark.AwaitingPayment, PayByUtc: Upcoming.AddDays(-1)),
            Upcoming.AddDays(-1));

        var banner = RenderAsStudent(id).WaitForElement("[data-testid=ev-unpaid-banner]");

        Assert.Contains(AutoCancelStart, banner.TextContent);
        Assert.DoesNotContain("otherwise the place goes to the queue", banner.TextContent);
    }

    [Fact]
    public void BookedStudentWhoOwesNothing_OnAClassThatMayBeCancelled_ReadsTheConditionInItsOwnBox()
    {
        var id = UseAutoCancelClass(payment: null, Upcoming.AddDays(-1));

        var cut = RenderAsStudent(id);

        Assert.Contains(AutoCancelStart, cut.WaitForElement("[data-testid=esv-autocancel]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=ev-unpaid-banner]"));
    }

    [Fact]
    public void AfterTheCheck_TheConditionIsNoLongerSaid()
    {
        var id = UseAutoCancelClass(payment: null, Upcoming.AddDays(-30));

        var cut = RenderAsStudent(id);

        cut.WaitForElement(".esv--booked");
        Assert.Empty(cut.FindAll("[data-testid=esv-autocancel]"));
    }
}
