// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.Scheduling;

// #13825 — the booked sheet's facts for a caller that is not a page (the first-party API). It asks the same clients EventDetail asks, each of which opens its own scope per call (ADR-0014), and
// hands the answers to the one mapping both use.
internal sealed class BookedClassClient(
    IEventDetailClient events, IEventAccessClient access, IStudentMembershipsClient memberships, IReleaseFlagGate releases, ILogger<BookedClassClient> logger) : IBookedClassClient
{
    public async Task<BookedClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        if (await events.GetMyBookingIdAsync(slotId, actor, cancellationToken).ConfigureAwait(false) is not { } bookingId
            || await events.GetAsync(slotId, cancellationToken).ConfigureAwait(false) is not { } model)
            return null;

        var mode = model.IsHybrid ? await events.GetMyAttendanceModeAsync(slotId, actor, cancellationToken).ConfigureAwait(false) : null;
        var seen = (await access.GetAsync(actor, slotId, cancellationToken).ConfigureAwait(false)).View;
        return BookedClassFacts.From(
            model, bookingId,
            await events.GetBookingPaymentStateAsync(slotId, bookingId, cancellationToken).ConfigureAwait(false),
            attendsOnline: mode == AttendanceMode.Online,
            movedLate: await events.IsMyBookingMovedLateAsync(slotId, actor, cancellationToken).ConfigureAwait(false),
            await events.IsMyBookingTrialAsync(slotId, bookingId, actor, cancellationToken).ConfigureAwait(false),
            countVisible: seen.Fields.HasFlag(EventField.BookedCount) || !seen.Visible,
            await ReadMembershipAsync(actor, bookingId, model, cancellationToken).ConfigureAwait(false),
            await events.GetLeaderReplacedOfferAsync(slotId, bookingId, cancellationToken).ConfigureAwait(false),
            releases.IsEnabled(ReleaseFlags.SchedulingMinBookingsCancel));
    }

    // A line of the sheet, not the sheet: a read that fails leaves it out.
    private async Task<BookedMembershipView?> ReadMembershipAsync(PlatformActorId actor, Guid bookingId, EventDetailViewModel model, CancellationToken cancellationToken)
    {
        try
        {
            return await memberships.GetBookedAsync(actor, bookingId, model.TenantId, model.StartUtc, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The membership of booking {BookingId} could not be read.", bookingId);
            return null;
        }
    }
}
