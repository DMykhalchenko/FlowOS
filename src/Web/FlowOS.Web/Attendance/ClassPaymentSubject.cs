// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Attendance;

/// <summary>
/// Whose payment phase 3 takes (EventDetail canon): a walk-in's part, from the start (#6362 PR 4b), or a booking made by
/// phone before it (#6397). Each keys a different order — <see cref="WalkInPaymentOrderId"/> or the booking's own.
/// </summary>
public readonly record struct ClassPaymentSubject(ClassPaymentSubjectKind Kind, Guid Id)
{
    public static ClassPaymentSubject WalkIn(Guid partId) => new(ClassPaymentSubjectKind.WalkIn, partId);

    public static ClassPaymentSubject Booking(Guid bookingId) => new(ClassPaymentSubjectKind.Booking, bookingId);
}
