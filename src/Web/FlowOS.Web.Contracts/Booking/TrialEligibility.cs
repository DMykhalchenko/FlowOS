// SPDX-License-Identifier: Apache-2.0
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

/// The facts the booking flow needs: whether this booking should be a trial, which billing mode it would
/// be claimed under, and the raw per-discipline history flag <c>Booking.Create</c> re-guards.
///
/// #3643 — <c>DiscountedPriceKopecks</c> is carried here, not re-read from the policy a second time, so a
/// caller that must charge online at booking time (BookingPage's immediate LiqPay checkout) prices the
/// charge off the SAME read that decided the booking is a discounted trial — never off <c>Slot.PriceKopecks</c>,
/// which is the class's full price and would silently overcharge a discounted-trial newcomer the moment the
/// two diverge (the case #3643 exists to introduce).
public readonly record struct TrialEligibility(bool TrialApplies, bool HasPriorInDiscipline, bool IsDiscounted, long? DiscountedPriceKopecks = null)
{
    public static TrialEligibility None { get; } = new(false, false, false, null);

    /// <summary>The one reading of «an ordinary group class» for every caller: the booking, the facts it reports to the domain and the mark of a listing.</summary>
    public static bool IsRegularClass(string? eventType) => eventType is nameof(ScheduleEventType.Class) or nameof(ScheduleEventType.Series);
}
