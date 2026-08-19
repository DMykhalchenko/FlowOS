// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Draws each present student's visit from the membership their BOOKING recorded, at seal (#3120).
/// Lives in the web host because it is the only layer that may see Attendance, Booking, CRM and
/// Memberships at once (#1904).
///
/// <para><b>The membership is READ, never re-resolved.</b> <c>Booking.MembershipId</c> is written when the
/// booking is made (#3108/#3096). A client may hold several memberships at once and the owner's rule
/// draws on the one expiring soonest, so resolving again at spend time can legitimately pick a
/// different one than the booking did — and then the wrong person's visit is spent, silently. This is
/// the whole reason #3104 threaded the recorded id instead of re-deriving it.</para>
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

    // Each operation runs in a FRESH child scope (ADR-0014 / #2453). A host sealing a class does it from
    // a Blazor circuit, and one circuit is one DI scope — so constructor-injecting these would share the
    // circuit's DbContext with every component on screen and race the next query against it. That
    // failure is an InvalidOperationException mid-seal, on the path that spends money.
    public SealedVisitConsumptionAdapter(
        IServiceScopeFactory scopeFactory,
        ILogger<SealedVisitConsumptionAdapter> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task ConsumeAsync(
        TenantId tenantId,
        Guid slotId,
        IReadOnlyList<SealedPresence> present,
        CancellationToken cancellationToken)
    {
        if (present.Count == 0)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var crm = sp.GetRequiredService<ICrmAdminClient>();
        var consume = sp.GetRequiredService<IMembershipConsumePort>();

        var bookings = await sp.GetRequiredService<IBookingAdminClient>()
            .GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);

        // subject -> the booking that admitted them. Built forward: booking -> CRM client -> linked
        // actor -> TrustSubjectRef. An unlinked client has no actor, so no subject, so no entry — they
        // hold no participant part either (DEC-057), and #3120 surfaces them in the roster as explicitly
        // not consumed rather than letting the absence read as "nobody booked".
        var admittedBy = new Dictionary<TrustSubjectRef, (Guid BookingId, Guid? MembershipId)>();
        var unchargeable = new List<Guid>();
        foreach (var booking in bookings)
        {
            if (!string.Equals(booking.Status, nameof(BookingStatus.Confirmed), StringComparison.Ordinal))
                continue;

            var client = await crm.GetClientAsync(tenantId, booking.ClientId, cancellationToken).ConfigureAwait(false);

            // An erased client (GDPR) is not a person to charge — the same exclusion SignUpListClient
            // makes on the sign-up side. Their booking row survives erasure; their membership must not
            // be drawn on afterwards.
            if (client is { IsErased: true })
                continue;

            if (client?.LinkedActorId is not { } actorId)
            {
                // DEC-057, and the owner's ruling that this stays VISIBLE rather than silent. A client
                // with no platform identity can hold no TrustSubjectRef, so no participant part, so no
                // presence to charge for — while holding a confirmed booking and possibly a membership
                // like anyone else. Consumption structurally cannot reach them until DEC-057's surrogate
                // subject ships.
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
            var subject = TrustSubjectRef.From(new PlatformActorId(actorId));
            if (!admittedBy.TryAdd(subject, (booking.Id, booking.MembershipId)))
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
            if (!admittedBy.TryGetValue(presence.Subject, out var admission))
            {
                // Present, but no confirmed booking carries them — a walk-in the host added on the day,
                // or a booking cancelled after the roster opened. Nothing to draw on; recorded rather
                // than swallowed, because "attended and never charged" is a real thing to see.
                _logger.LogInformation(
                    "Sealed occurrence for slot {SlotId}: attendance {AttendanceId} has no confirmed booking — no visit consumed.",
                    slotId, presence.AttendanceId);
                continue;
            }

            // Null is pay-per-class, not a failure (#3096). They attended having paid another way.
            if (admission.MembershipId is not { } membershipId)
                continue;

            // #3125 review — EVERY STUDENT IS DRAWN INDEPENDENTLY, and a failure is loud and named.
            //
            // Nothing retries this (see ISealedVisitConsumptionPort): the seal is already durable, the
            // host path refuses a second Seal, and the timeout sweep only ever selects OPEN occurrences.
            // So an exception escaping here would abandon every student after this one — a half-charged
            // class, permanently, with no record of where it stopped. Worse, it would propagate into the
            // timeout sweep, where one unpaid class would stop every other occurrence being sealed.
            //
            // Catching per student turns a silent partial loss into a list someone can act on. It is not
            // a substitute for the outbox (#2544); it is the honest interim.
            try
            {
                await consume
                    .ConsumeVisitAsync(tenantId, membershipId, presence.AttendanceId, admission.BookingId, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Error, not Warning: a visit that should have been spent and was not is money the studio
                // will not otherwise learn it is owed. Every id needed for manual repair is on the line.
                _logger.LogError(
                    ex,
                    "Sealed occurrence for slot {SlotId}: FAILED to draw a visit from membership {MembershipId} "
                    + "for attendance {AttendanceId} (booking {BookingId}). Nothing will retry this — the seal is "
                    + "already durable and no path re-visits a sealed occurrence. Manual repair required.",
                    slotId, membershipId, presence.AttendanceId, admission.BookingId);
            }
        }
    }
}
