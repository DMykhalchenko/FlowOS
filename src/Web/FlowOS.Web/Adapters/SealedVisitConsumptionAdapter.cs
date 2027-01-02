// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Draws each present student's visit from the membership that admitted them, at seal (#3120): the
/// membership their BOOKING recorded, or — when no confirmed booking claims them — the one recorded
/// directly on their WALK-IN part at admission (#6398, DEC-148 rule 1's phone door, scenario S7). Lives
/// in the web host because it is the only layer that may see Attendance, Booking, CRM and Memberships at
/// once (#1904).
///
/// <para><b>The membership is READ, never re-resolved.</b> <c>Booking.MembershipId</c> is written when the
/// booking is made (#3108/#3096), and <c>ParticipantPart.MembershipId</c> is written the same way, once,
/// when a walk-in is first attached (#6398). A client may hold several memberships at once and the
/// owner's rule draws on the one expiring soonest, so resolving again at spend time can legitimately pick
/// a different one than admission did — and then the wrong person's visit is spent, silently. This is the
/// whole reason #3104 threaded the recorded id instead of re-deriving it, and #6398 repeats the same
/// discipline for the walk-in path rather than calling <c>UsableMembershipLookup</c> a second time here.</para>
///
/// <para><b>Subjects are matched forward.</b> Bookings resolve to actors, actors are wrapped with
/// <c>TrustSubjectRef.From</c>, and the resulting refs are compared to the parts'. The opaque value is
/// never read back as a person id — DEC-022 says outright it must not be assumed to join to a person
/// row, and derived ids / an erasure sentinel stay open. If opacity ever stops being identity this
/// match finds nobody and spends nothing, which is the safe direction to fail in.</para>
/// </summary>
internal sealed class SealedVisitConsumptionAdapter : ISealedVisitConsumptionPort
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SealedVisitConsumptionAdapter> _logger;
    private readonly TimeProvider _time;
    private readonly TeacherVisitRedemption _teacherDraw;

    // Each operation runs in a FRESH child scope (ADR-0014 / #2453). A host sealing a class does it from
    // a Blazor circuit, and one circuit is one DI scope — so constructor-injecting these would share the
    // circuit's DbContext with every component on screen and race the next query against it. That
    // failure is an InvalidOperationException mid-seal, on the path that spends money.
    public SealedVisitConsumptionAdapter(
        IServiceScopeFactory scopeFactory,
        ILogger<SealedVisitConsumptionAdapter> logger,
        TimeProvider time,
        TeacherVisitRedemption teacherDraw)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _time = time;
        _teacherDraw = teacherDraw;
    }

    public async Task<IReadOnlyList<FailedVisitDraw>> ConsumeAsync(
        TenantId? tenantId,
        Guid slotId,
        DateTimeOffset classEndedAt,
        IReadOnlyList<SealedPresence> present,
        CancellationToken cancellationToken)
    {
        if (present.Count == 0)
            return [];

        // #12666 — whoever no studio membership covered (everyone, at a class with no studio) is offered to the teacher's own abonement.
        // A studio membership always wins, so nobody is drawn twice for one visit.
        var failed = new List<FailedVisitDraw>();
        var uncovered = new List<SealedPresence>();
        if (tenantId is { } studio)
            await ConsumeStudioAsync(studio, slotId, classEndedAt, present, failed, uncovered, cancellationToken).ConfigureAwait(false);
        else
            uncovered.AddRange(present);

        failed.AddRange(await _teacherDraw.RedeemAsync(slotId, classEndedAt, uncovered, cancellationToken).ConfigureAwait(false));
        return failed;
    }

    private async Task ConsumeStudioAsync(
        TenantId tenantId,
        Guid slotId,
        DateTimeOffset classEndedAt,
        IReadOnlyList<SealedPresence> present,
        List<FailedVisitDraw> failed,
        List<SealedPresence> uncovered,
        CancellationToken cancellationToken)
    {

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var crm = sp.GetRequiredService<ICrmAdminClient>();
        var bookings = await sp.GetRequiredService<IBookingAdminClient>()
            .GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);

        // subject -> the booking that admitted them. Built forward: booking -> CRM client -> linked
        // actor -> TrustSubjectRef. An unlinked client has no actor, so no subject, so no entry — they
        // hold no participant part either (DEC-057), and #3120 surfaces them in the roster as explicitly
        // not consumed rather than letting the absence read as "nobody booked".
        var admittedBy = new Dictionary<TrustSubjectRef, (Guid BookingId, Guid? MembershipId, Guid ClientId)>();
        var unchargeable = new List<Guid>();
        foreach (var booking in bookings)
        {
            if (!string.Equals(booking.Status, nameof(BookingStatus.Confirmed), StringComparison.Ordinal))
                continue;

            // #12681 — a student's own booking (a teacher's class in a rented hall, #7480) has no studio client and no studio membership,
            // and BookingDto.ClientId throws for it: reading it here threw out of the seal handler after the seal was saved.
            if (booking.SubjectKind != BookingSubjectKind.Client)
                continue;

            var client = await crm.GetClientAsync(tenantId, booking.ClientId, cancellationToken).ConfigureAwait(false);

            // An erased client (GDPR) is not a person to charge — the same exclusion SignUpListClient
            // makes on the sign-up side. Their booking row survives erasure; their membership must not
            // be drawn on afterwards.
            if (client is { IsErased: true })
                continue;

            var childSubject = client is { LinkedActorId: null }
                && await SharedMembershipChild.IsAsync(sp.GetRequiredService<IMembershipRepository>(), tenantId, booking.MembershipId, client.Id, cancellationToken).ConfigureAwait(false)
                    ? TrustSubjectRef.From(tenantId, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(client.Id))
                    : (TrustSubjectRef?)null;
            if (childSubject is null && client?.LinkedActorId is null)
            {
                // DEC-057, and the owner's ruling that this stays VISIBLE rather than silent. A client
                // with no platform identity can hold no TrustSubjectRef, so no participant part, so no
                // presence to charge for — while holding a confirmed booking and possibly a membership
                // like anyone else. The one exception is the child above (#13667): their surrogate draws.
                //
                // Charging some clients and not others is tolerable while it is KNOWN; it is the
                // silence that is not. A studio must be able to see who attended on a membership that
                // was never drawn on, so this is a warning with the booking named, not a debug line.
                if (booking.MembershipId is not null)
                    unchargeable.Add(booking.Id);
                continue;
            }

            // #3125 review — FIRST WINS, and a collision is reported rather than silently resolved.
            //
            // Two confirmed bookings for one client on one slot should be impossible: Booking.Confirm
            // throws booking.duplicate_active_booking. But that guard is a check-then-act on a flag the
            // CALLER supplies (CreateBookingCommand:52 → Confirm), not a database constraint, so a race
            // can still land two. Assigning by indexer would then pick whichever happened to be enumerated
            // last — a person charged against an arbitrary booking, so possibly the wrong membership, with
            // nothing anywhere saying a choice was made.
            var subject = childSubject ?? TrustSubjectRef.From(new PlatformActorId(client!.LinkedActorId!.Value));
            if (!admittedBy.TryAdd(subject, (booking.Id, booking.MembershipId, booking.ClientId)))
                _logger.LogWarning(
                    "Sealed occurrence for slot {SlotId}: client {ClientId} has more than one confirmed booking "
                    + "(booking.duplicate_active_booking should have prevented this). Drawing on the first; "
                    + "booking {IgnoredBookingId} was ignored.",
                    slotId, booking.ClientId, booking.Id);
        }

        if (unchargeable.Count > 0)
            _logger.LogWarning(
                "Sealed occurrence for slot {SlotId}: {Count} confirmed booking(s) hold a membership but belong to "
                + "clients with no platform account, so no visit can be drawn (DEC-057). Bookings: {BookingIds}",
                slotId, unchargeable.Count, string.Join(", ", unchargeable));

        foreach (var presence in present)
        {
            if (admittedBy.TryGetValue(presence.Subject, out var admission))
            {
                // Null is pay-per-class, not a failure (#3096). They attended having paid another way.
                if (admission.MembershipId is { } membershipId)
                    await DrawAsync(membershipId, presence.AttendanceId, admission.BookingId, admission.ClientId).ConfigureAwait(false);
                continue;
            }

            // #6398 — no confirmed booking claims this subject, but the walk-in itself recorded a
            // membership at admission (AttachConfirmedWalkIn, the phone door's S7). A confirmed booking
            // always wins when one exists — checked above, before this branch is ever reached — so the
            // same person is never drawn on twice. There is no real booking to name here, so bookingId is
            // Guid.Empty rather than an invented one; the event's BookingId is descriptive, not a key
            // (#3093/#3114 — idempotency rests on AttendanceId alone).
            if (presence.MembershipId is { } walkInMembershipId)
            {
                await DrawAsync(walkInMembershipId, presence.AttendanceId, Guid.Empty, null).ConfigureAwait(false);
                continue;
            }

            // Present, but nothing — no confirmed booking, no membership recorded on the walk-in itself —
            // carries them: a walk-in the host added on the day with nothing covering them, or a booking
            // cancelled after the roster opened. Nothing to draw on; recorded rather than swallowed,
            // because "attended and never charged" is a real thing to see.
            _logger.LogInformation(
                "Sealed occurrence for slot {SlotId}: attendance {AttendanceId} has no confirmed booking — no visit consumed.",
                slotId, presence.AttendanceId);
            uncovered.Add(presence);
        }

        // #3125 review — EVERY STUDENT IS DRAWN INDEPENDENTLY, and a failure is loud and named.
        //
        // Nothing retries this (see ISealedVisitConsumptionPort): the seal is already durable, the host
        // path refuses a second Seal, and the timeout sweep only ever selects OPEN occurrences. So an
        // exception escaping here would abandon every student after this one — a half-charged class,
        // permanently, with no record of where it stopped. Worse, it would propagate into the timeout
        // sweep, where one unpaid class would stop every other occurrence being sealed.
        //
        // Catching per student turns a silent partial loss into a list someone can act on. It is not a
        // substitute for the outbox (#2544); it is the honest interim.
        async Task DrawAsync(Guid membershipId, Guid attendanceId, Guid bookingId, Guid? clientId)
        {
            try
            {
                // #12392 — a scope per draw: a failed save leaves its changes tracked in that scope's DbContext, and a shared one
                // would save them again with the next student's draw.
                await using var drawScope = _scopeFactory.CreateAsyncScope();
                var consume = drawScope.ServiceProvider.GetRequiredService<IMembershipConsumePort>();
                await consume.ConsumeVisitAsync(tenantId, membershipId, attendanceId, bookingId, clientId, classEndedAt, cancellationToken).ConfigureAwait(false);
            }
            // AUD-MEMB-008 — the unique index on (membership, attendance) refused a second draw: a concurrent or repeated
            // draw already took this visit, so nothing is owed and nothing needs repair. Logging it as a failed draw sent a
            // person to repair a class that had been charged.
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                _logger.LogInformation(
                    "Sealed occurrence for slot {SlotId}: the visit for attendance {AttendanceId} on membership {MembershipId} "
                    + "was already drawn (unique-index duplicate); nothing to repair.",
                    slotId, attendanceId, membershipId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Every id needed for manual repair is on the line. A membership's own refusal is a Warning (#14054):
                // the studio learns of it from the failed draw recorded below.
                _logger.Log(
                    VisitDrawRefusal.LevelOf(ex),
                    ex,
                    "Sealed occurrence for slot {SlotId}: FAILED to draw a visit from membership {MembershipId} "
                    + "for attendance {AttendanceId} (booking {BookingId}). Nothing will retry this — the seal is "
                    + "already durable and no path re-visits a sealed occurrence. Manual repair required.",
                    slotId, membershipId, attendanceId, bookingId);

                // #8656 — also a durable fact the studio is told about: the caller records it on the sealed occurrence.
                failed.Add(new FailedVisitDraw(attendanceId, membershipId, ReasonOf(ex), _time.GetUtcNow()));
            }
        }
    }

    internal static string ReasonOf(Exception ex)
        => ex is InvalidOperationException && DomainErrorLocalizer.IsDomainErrorCode(ex.Message) ? ex.Message : FailedVisitDraw.Unknown;
}
