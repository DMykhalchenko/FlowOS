// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A person's own booking as the class row draws it: one mapping for the web feed and for the app's list (#13817), so the two cannot say different things about one class.
internal static class StudentBookingRow
{
    internal static FeedEventItemDto From(
        EnrichedBookingDto b, BookingPaymentFacts? payment, string? face = null, ViewerAttendanceMark pastMark = ViewerAttendanceMark.Unknown)
        => new(
            SlotId: b.SlotId,
            Title: b.SlotTitle,
            StartUtc: b.StartUtc,
            EndUtc: b.EndUtc,
            StudioName: b.TenantName,
            InstructorDisplayName: b.InstructorDisplayName,
            // A bare media ref, not a URL — FlowCard builds /media/{ref} itself (#3328).
            InstructorPhotoUrl: face,
            BookingId: b.BookingId,
            PastMark: pastMark,
            PaymentMark: payment?.Mark ?? BookingPaymentMark.None,
            DueKopecks: payment?.DueKopecks,
            PayBy: payment?.PayByUtc,
            OnSiteOnly: payment?.OnSiteOnly ?? false,
            IsIndividual: b.IsIndividual,
            Format: ClassFormatName.Parse(b.Format),
            OriginalStart: b.OriginalStart,
            ResumeAt: b.ResumeAtUtc,
            Cancelled: b.SlotCancelled,
            InAlarm: b.SlotInAlarm,
            StudioAddress: b.StudioAddress,
            LeaderReplaced: b.LeaderReplaced,
            SpaceId: b.TenantId == Guid.Empty ? null : b.TenantId,
            DisciplineKey: b.Discipline,
            SecondDisciplineKey: b.SecondDiscipline);
}
