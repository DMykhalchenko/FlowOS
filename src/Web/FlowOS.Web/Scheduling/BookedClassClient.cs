// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Scheduling;

// #13825 — the booked sheet's facts for a caller that is not a page (the first-party API). It asks the same clients EventDetail asks, each of which opens its own scope per call (ADR-0014), and
// hands the answers to the one mapping both use.
internal sealed class BookedClassClient(
    IEventDetailClient events, IEventAccessClient access, IStudentMembershipsClient memberships, IReleaseFlagGate releases, IBookingStudentNoteClient notes,
    IRescheduleClient moves, ClassSeriesDates series, TimeProvider clock, ILogger<BookedClassClient> logger) : IBookedClassClient
{
    // How far ahead a booking can be moved, as in the web's step.
    private static readonly TimeSpan MoveWindow = TimeSpan.FromDays(30);

    public async Task<BookedClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        if (await events.GetMyBookingIdAsync(slotId, actor, cancellationToken).ConfigureAwait(false) is not { } bookingId
            || await events.GetAsync(slotId, cancellationToken).ConfigureAwait(false) is not { } model)
            return null;

        var mode = model.IsHybrid ? await events.GetMyAttendanceModeAsync(slotId, actor, cancellationToken).ConfigureAwait(false) : null;
        var ofTheSpace = await IsOfTheSpaceAsync(actor, model, bookingId, cancellationToken).ConfigureAwait(false);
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
            releases.IsEnabled(ReleaseFlags.SchedulingMinBookingsCancel),
            note: ofTheSpace ? await ReadNoteAsync(actor, model.TenantId!.Value, bookingId, cancellationToken).ConfigureAwait(false) : null,
            writeHref: BookedClassFacts.WriteHref(model, actor.Value),
            canMove: ofTheSpace) with
        {
            SeriesDates = await series.ReadAsync(slotId, booked: true, cancellationToken).ConfigureAwait(false),
        };
    }

    public async Task<bool> SetNoteAsync(PlatformActorId actor, Guid slotId, string note, CancellationToken cancellationToken) =>
        await FindOfTheSpaceAsync(actor, slotId, cancellationToken).ConfigureAwait(false) is { } mine
        && await notes.SetAsync(mine.Space, mine.BookingId, actor, note, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<BookingMoveTarget>> GetMoveTargetsAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (await FindOfTheSpaceAsync(actor, slotId, cancellationToken).ConfigureAwait(false) is not { } mine || mine.Model.StartUtc <= now)
            return [];

        var payment = await events.GetBookingPaymentStateAsync(slotId, mine.BookingId, cancellationToken).ConfigureAwait(false);
        var onMembership = payment?.Mark == BookingPaymentMark.Membership;
        return [.. (await moves.GetCandidateSlotsAsync(mine.Space, slotId, now, now + MoveWindow, cancellationToken).ConfigureAwait(false))
            .OrderBy(s => s.StartUtc)
            .Select(s => new BookingMoveTarget(
                s.Id, s.Title, s.StartUtc, s.HallName, s.Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online), s.Capacity, s.Confidential ? null : s.Capacity - s.Available,
                onMembership ? 0 : (s.PriceKopecks ?? 0) - (mine.Model.PriceKopecks ?? 0)))];
    }

    public async Task<RescheduleOutcome> MoveAsync(PlatformActorId actor, Guid slotId, Guid toSlotId, CancellationToken cancellationToken)
    {
        // The new seat is taken before the old one is given back, so a class that has begun is refused here: afterwards the person would hold both.
        var now = clock.GetUtcNow();
        if (toSlotId == slotId || await FindOfTheSpaceAsync(actor, slotId, cancellationToken).ConfigureAwait(false) is not { } mine || mine.Model.StartUtc <= now)
            return RescheduleOutcome.NotFound;

        // The class is named by the caller, so it must be one the step offers: of the same space, and open to anybody. One that has just filled is no longer offered, and that is said by its name.
        var offered = await moves.GetCandidateSlotsAsync(mine.Space, slotId, now, now + MoveWindow, cancellationToken).ConfigureAwait(false);
        if (offered.All(s => s.Id != toSlotId))
            return await events.GetAsync(toSlotId, cancellationToken).ConfigureAwait(false) is { IsIndividual: false } other && other.TenantId == mine.Space && other.Booked >= other.Capacity
                ? RescheduleOutcome.NewSlotFull
                : RescheduleOutcome.NotFound;

        return await moves.RescheduleAsync(slotId, mine.BookingId, toSlotId, actor, cancellationToken).ConfigureAwait(false);
    }

    private sealed record OfTheSpace(Guid Space, Guid BookingId, EventDetailViewModel Model);

    private async Task<OfTheSpace?> FindOfTheSpaceAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken) =>
        await events.GetMyBookingIdAsync(slotId, actor, cancellationToken).ConfigureAwait(false) is { } bookingId
        && await events.GetAsync(slotId, cancellationToken).ConfigureAwait(false) is { } model
        && await IsOfTheSpaceAsync(actor, model, bookingId, cancellationToken).ConfigureAwait(false)
            ? new OfTheSpace(model.TenantId!.Value, bookingId, model)
            : null;

    // A note and a move belong to a booking the space holds: not to a class with no space, nor to one made with its teacher in a rented hall (#11737).
    private async Task<bool> IsOfTheSpaceAsync(PlatformActorId actor, EventDetailViewModel model, Guid bookingId, CancellationToken cancellationToken) =>
        model.TenantId is not null && !await events.IsMyBookingActorKeyedAsync(bookingId, actor, cancellationToken).ConfigureAwait(false);

    // A line of the sheet, like the membership below.
    private async Task<string?> ReadNoteAsync(PlatformActorId actor, Guid space, Guid bookingId, CancellationToken cancellationToken)
    {
        try
        {
            return (await notes.GetOwnAsync(space, bookingId, actor, cancellationToken).ConfigureAwait(false))?.Note;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The note of booking {BookingId} could not be read.", bookingId);
            return null;
        }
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
