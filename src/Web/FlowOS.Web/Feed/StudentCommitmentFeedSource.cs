// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Profile;

namespace FlowOS.Web.Feed;

// «Актуальне» commitment source (#2061): a student's OWN bookings ARE their commitments — the spine
// of the consumer feed. Confirmed future bookings sit above «зараз»; the past week's attended
// (also confirmed) bookings scroll below into «Історія» → the «в календар» terminus. Cross-tenant by
// design (#2017); ClientId is the student's own actor id (see IStudentBookingClient).
internal sealed class StudentCommitmentFeedSource
{
    // A commitment is a CONFIRMED booking — symmetric on both sides of «зараз». Anything still
    // Requested (never accepted by the studio) or Cancelled is not a commitment: past Requested must
    // not read as "attended", so we match on Confirmed rather than "not Cancelled". Note (#2061
    // follow-up): a *future* Requested booking is intentionally absent here — pending-confirmation
    // requests surface via the booking flow, not the commitment feed, until confirmed.
    private static readonly string Confirmed = BookingStatus.Confirmed.ToString();

    private readonly IStudentBookingClient _bookings;
    private readonly ISlotAttendanceProjectionClient _attendance;
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IBookingPaymentMarkClient _paymentMarks;

    public StudentCommitmentFeedSource(
        IStudentBookingClient bookings, ISlotAttendanceProjectionClient attendance, IPersonAvatarClient personAvatar,
        IBookingPaymentMarkClient paymentMarks)
    {
        _bookings = bookings;
        _attendance = attendance;
        _personAvatar = personAvatar;
        _paymentMarks = paymentMarks;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        // #2965 — key by the ACTOR, not new ClientId(actorId.Value): a booking is stored under the
        // per-tenant CRM client id, so the client resolves the actor to their linked CRM client(s).
        var upcoming = await _bookings.GetUpcomingBookingsAsync(actorId, CancellationToken.None).ConfigureAwait(false);
        var history = await _bookings.GetBookingHistoryAsync(actorId, CancellationToken.None).ConfigureAwait(false);

        // Confirmed on both sides, trimmed to the caller's window, deduped by booking id.
        var bookings = upcoming.Concat(history)
            .Where(b => b.Status == Confirmed)
            .Where(b => b.StartUtc >= from && b.StartUtc < to)
            .DistinctBy(b => b.BookingId)
            .ToList();

        // #3110 — the viewer's OWN participation on a PAST class they booked, projected from the sealed
        // occurrence's part keyed by THIS actor — never inferred from the booking. Only past rows need it
        // (a future class has no attendance), and bookings span studios, so resolve per tenant. Future
        // rows keep ViewerAttendanceMark.Unknown → the plain «Відбулося».
        var now = DateTimeOffset.UtcNow;
        var outcomes = await ResolvePastOutcomesAsync(bookings, now, CancellationToken.None).ConfigureAwait(false);

        // #13667 / D52-X107 — the classes booked for a child of the viewer's shared membership (not yet over), named on the row; one row per class.
        var children = (await _bookings.GetChildBookingsAsync(actorId, CancellationToken.None).ConfigureAwait(false))
            .Where(c => c.Booking.StartUtc >= from && c.Booking.StartUtc < to)
            .GroupBy(c => c.Booking.SlotId)
            .ToDictionary(g => g.Key, g => (First: g.First().Booking, Names: (IReadOnlyList<string>)[.. g.Select(c => c.ChildName).Order(StringComparer.CurrentCulture)]));
        var ownSlots = bookings.Select(b => b.SlotId).ToHashSet();
        var childOnly = children.Where(c => !ownSlots.Contains(c.Key)).Select(c => c.Value.First).ToList();
        List<EnrichedBookingDto> listed = [.. bookings, .. childOnly];

        // #5565 — the instructor's face, batch-resolved same as the role feeds (#2681): one query for
        // every distinct instructor across this student's own bookings, not one per row.
        var faces = await _personAvatar
            .GetManyAsync(
                [.. listed
                    .Where(b => b.InstructorActorId.HasValue)
                    .Select(b => new PlatformActorId(b.InstructorActorId!.Value))
                    .Distinct()],
                CancellationToken.None)
            .ConfigureAwait(false);

        // #5622 — one Payments read per booking (batched into one DI scope), so the card can say
        // Оплачено/Очікує оплату/Абонемент/Повернено instead of only "booked". A membership-drawn seat
        // skips the Payments read entirely (MembershipId is the whole answer — see the client).
        var payments = await _paymentMarks.ReadManyAsync(
            [.. listed.Select(b => (new TenantId(b.TenantId), b.BookingId, b.MembershipId.HasValue))],
            CancellationToken.None).ConfigureAwait(false);

        return listed.Select(b =>
        {
            var row = Map(b, actorId, now, outcomes, faces, payments);
            return children.TryGetValue(b.SlotId, out var booked)
                ? row with { BookedChildren = booked.Names, BookedChildOnly = !ownSlots.Contains(b.SlotId) }
                : row;
        }).ToList<IEventFeedItem>();
    }

    private async Task<IReadOnlyDictionary<(Guid Tenant, Guid Slot), SlotAttendanceOutcome>> ResolvePastOutcomesAsync(
        IReadOnlyList<EnrichedBookingDto> bookings, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var result = new Dictionary<(Guid, Guid), SlotAttendanceOutcome>();
        foreach (var byTenant in bookings.Where(b => b.EndUtc <= now).GroupBy(b => b.TenantId))
        {
            var slotIds = byTenant.Select(b => b.SlotId).Distinct().ToList();
            var perSlot = await _attendance.ForSlotsAsync(byTenant.Key, slotIds, cancellationToken).ConfigureAwait(false);
            foreach (var (slotId, outcome) in perSlot)
                result[(byTenant.Key, slotId)] = outcome;
        }
        return result;
    }

    private static FeedEventItemDto Map(
        EnrichedBookingDto b, PlatformActorId actorId, DateTimeOffset now,
        IReadOnlyDictionary<(Guid Tenant, Guid Slot), SlotAttendanceOutcome> outcomes,
        IReadOnlyDictionary<Guid, string> faces,
        BookingPaymentRead payments)
    {
        var pastMark = b.EndUtc <= now && outcomes.TryGetValue((b.TenantId, b.SlotId), out var outcome)
            ? outcome.MarkFor(actorId.Value)
            : ViewerAttendanceMark.Unknown;

        // Only people who HAVE a face come back — a missing key is «no photo», which FlowCard already
        // renders as the initial-letter fallback (same contract as FeedSlotMapper, #5565).
        var face = b.InstructorActorId is { } actorRef && faces.TryGetValue(actorRef, out var avatarRef)
            ? avatarRef
            : null;

        return new FeedEventItemDto(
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
            PaymentMark: payments.Marks.GetValueOrDefault(b.BookingId, BookingPaymentMark.None),
            DueKopecks: payments.Dues.TryGetValue(b.BookingId, out var due) ? due.OutstandingKopecks : null,
            PayBy: payments.Dues.TryGetValue(b.BookingId, out var dueBy) ? dueBy.PayByUtc : null,
            OnSiteOnly: payments.OnSiteOnly?.Contains(b.BookingId) ?? false,
            IsIndividual: b.IsIndividual,
            Format: FeedSlotMapper.ParseFormat(b.Format),
            OriginalStart: b.OriginalStart,
            ResumeAt: b.ResumeAtUtc,
            Cancelled: b.SlotCancelled,
            InAlarm: b.SlotInAlarm,
            StudioAddress: b.StudioAddress,
            LeaderReplaced: b.LeaderReplaced,
            SpaceId: b.TenantId,
            DisciplineKey: b.Discipline,
            SecondDisciplineKey: b.SecondDiscipline);
    }
}
