// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.People;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Payments;

/// <summary>
/// #6443 — resolves what an admin-picked class occurrence means for the checkout page: an existing
/// confirmed booking, a freshly created one (occurrence not conducted yet), or a walk-in participation
/// (occurrence conducting now). Composed entirely from existing scope-isolated Web clients (ADR-0014) —
/// it needs no <see cref="Microsoft.Extensions.DependencyInjection.IServiceScopeFactory"/> of its own,
/// because <see cref="IScheduleAdminClient"/>/<see cref="IBookingAdminClient"/>/
/// <see cref="IAttendanceAdminClient"/>/<see cref="ICrmAdminClient"/> already manage theirs.
/// </summary>
public interface IClassCheckoutClient
{
    /// <summary>Upcoming and recent-past occurrences a checkout can be generated for (owner ruling
    /// 2026-09-27, #6443): a studio may record payment after the fact, not only ahead of a class.</summary>
    Task<IReadOnlyList<CheckoutableOccurrenceDto>> GetOccurrencesAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<ClassCheckoutSubjectResult> ResolveSubjectAsync(
        TenantId tenantId, Guid slotId, Guid clientId, PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>#12056 — the first step of <see cref="ResolveSubjectAsync"/> alone: this client's confirmed booking of the class, or null. Creates nothing.</summary>
    Task<ClassPaymentSubject?> FindBookingSubjectAsync(TenantId tenantId, Guid slotId, Guid clientId, CancellationToken cancellationToken);

    /// <summary>#6453 — who's on this occurrence's roster, for the checkout page's attendee-first client
    /// picker ("сперва тех, кто на событии", owner ruling 2026-09-28): every CONFIRMED booking, regardless
    /// of attendance/check-in state — a walk-in not yet on a confirmed booking has no seat to charge for
    /// through this path and stays reachable only via the general search below it.</summary>
    Task<IReadOnlyList<ClientDto>> GetAttendeesAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}

public sealed record CheckoutableOccurrenceDto(
    Guid SlotId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    int Capacity, string InstructorDisplayName, string HallName, long? PriceKopecks);

public sealed record ClassCheckoutSubjectResult(ClassPaymentSubject? Subject, string? ErrorCode)
{
    public static ClassCheckoutSubjectResult Resolved(ClassPaymentSubject subject) => new(subject, null);
    public static ClassCheckoutSubjectResult Refused(string code) => new(null, code);
}

public sealed class ClassCheckoutClient : IClassCheckoutClient
{
    // #6443 — the picker's window (owner ruling: upcoming AND recent past). Wide enough to cover "the
    // client came back to pay for last week's class" without listing the studio's whole history.
    private static readonly TimeSpan RecentPast = TimeSpan.FromDays(14);
    private static readonly TimeSpan Upcoming = TimeSpan.FromDays(60);

    private readonly IScheduleAdminClient _scheduleClient;
    private readonly IBookingAdminClient _bookingClient;
    private readonly IAttendanceAdminClient _attendanceClient;
    private readonly ICrmAdminClient _crmClient;
    private readonly TimeProvider _clock;
    private readonly IReleaseFlagGate _flags;

    public ClassCheckoutClient(
        IScheduleAdminClient scheduleClient, IBookingAdminClient bookingClient,
        IAttendanceAdminClient attendanceClient, ICrmAdminClient crmClient, TimeProvider clock, IReleaseFlagGate flags)
    {
        _scheduleClient = scheduleClient;
        _bookingClient = bookingClient;
        _attendanceClient = attendanceClient;
        _crmClient = crmClient;
        _clock = clock;
        _flags = flags;
    }

    public async Task<IReadOnlyList<CheckoutableOccurrenceDto>> GetOccurrencesAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var slots = await _scheduleClient
            .GetSlotsInWindowAsync(tenantId, now - RecentPast, now + Upcoming, cancellationToken)
            .ConfigureAwait(false);
        var halls = await _scheduleClient.GetHallsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hallNames = halls.ToDictionary(h => h.Id, h => h.Name);

        // Draft slots are not yet published (nothing to charge for) and cancelled ones no longer happen —
        // GetSlotsInWindowAsync itself returns every status, deliberately (the ops feed's own contract), so
        // this picker narrows it rather than the shared query.
        var candidates = slots
            .Where(s => string.Equals(s.Status, "BookingOpen", StringComparison.OrdinalIgnoreCase))
            // #11777, DEC-276 — a teacher's class the actor route holds cannot be booked for a studio client: the checkout would answer booking.slot_not_found, so the picker does not offer it.
            .Where(s => !ActorSlotBooker.IsActorRouteOfHallClass(s.OwnedByPractitioner, s.Confidential, _flags))
            .ToList();

        // Owner ruling 2026-09-28 (#6460): don't offer an occurrence the checkout can never be generated
        // for. A Sealed roster refuses any retroactive attach (act.occurrence_already_sealed); an
        // already-started occurrence whose roster was never opened has no booking path left either
        // (Booking.Create itself refuses once nowUtc >= slotStartUtc) and no roster to walk in against —
        // both currently only surface on submit, inside ResolveSubjectAsync below. One batch roster-state
        // read for the whole window, not one GetRosterForSlotAsync per candidate (see the client method's
        // own comment for why that would be wrong, not just slower).
        var statuses = await _attendanceClient
            .GetOccurrenceStatusesForSlotsAsync(tenantId.Value, candidates.Select(s => s.Id).ToList(), cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Where(s => statuses.TryGetValue(s.Id, out var status)
                ? status != OccurrenceStatus.Sealed
                : s.StartUtc > now) // never opened: only bookable while it has not started yet
            .OrderBy(s => s.StartUtc)
            .Select(s => new CheckoutableOccurrenceDto(
                s.Id, s.Title, s.StartUtc, s.EndUtc, s.Capacity, s.InstructorDisplayName,
                s.HallId is { } hallId && hallNames.TryGetValue(hallId, out var name) ? name : string.Empty,
                s.PriceKopecks))
            .ToList();
    }

    // #6453 — confirmed bookings joined to their client, same resolution SignUpListClient.ResolveEntryAsync
    // uses for a class's sign-up list: an erased client is skipped (nothing to display), and a booking
    // whose client can no longer be resolved is skipped without failing the rest of the roster.
    public async Task<IReadOnlyList<ClientDto>> GetAttendeesAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var bookings = await _bookingClient.GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        var attendees = new List<ClientDto>();
        foreach (var booking in bookings)
        {
            if (!string.Equals(booking.Status, "Confirmed", StringComparison.OrdinalIgnoreCase))
                continue;

            var client = await _crmClient.GetClientAsync(tenantId, booking.ClientId, cancellationToken).ConfigureAwait(false);
            if (client is not null && !client.IsErased)
                attendees.Add(client);
        }

        // #11449 — the pay-link picker lists them by name, not in booking order.
        return [.. attendees.ByName(a => $"{a.FirstName} {a.LastName}", a => a.Id)];
    }

    public async Task<ClassCheckoutSubjectResult> ResolveSubjectAsync(
        TenantId tenantId, Guid slotId, Guid clientId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        // 1. An existing confirmed booking on this occurrence for this client wins outright — the same
        // ClassPaymentSubject the roster's own «Оплатити» resumes against, so a duplicate checkout is
        // impossible by construction (Order.EnsureChargeable / uq_payments_tenant_order_id, unchanged).
        if (await FindBookingSubjectAsync(tenantId, slotId, clientId, cancellationToken).ConfigureAwait(false) is { } booked)
            return ClassCheckoutSubjectResult.Resolved(booked);

        var roster = await _attendanceClient.GetRosterForSlotAsync(tenantId.Value, slotId, cancellationToken).ConfigureAwait(false);

        // 2. Sealed: the roster is closed and nothing can be retroactively attached to it (owner ruling:
        // refuse rather than build a new domain capability for this).
        if (roster.State == RosterStateKind.Sealed)
            return ClassCheckoutSubjectResult.Refused("act.occurrence_already_sealed");

        // 3. Not conducted yet: there is no roster to attach a walk-in to, so this is a plain booking — the
        // same path /admin/bookings/new uses. Booking.Create itself refuses once the slot has started
        // (nowUtc >= slotStartUtc), which is exactly right for a PAST occurrence whose conduct was never
        // opened: there both a booking and a walk-in are genuinely impossible, and the refusal says so.
        if (roster.State == RosterStateKind.NotOpen)
        {
            var availability = await _scheduleClient.GetAvailabilityAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
            if (availability is null)
                return ClassCheckoutSubjectResult.Refused("schedule.slot_not_found");

            try
            {
                var booking = await _bookingClient
                    .CreateBookingAsync(tenantId, clientId, slotId, availability.Capacity, cancellationToken)
                    .ConfigureAwait(false);
                return ClassCheckoutSubjectResult.Resolved(ClassPaymentSubject.Booking(booking.Id));
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return ClassCheckoutSubjectResult.Refused(ex.Message);
            }
        }

        // 4. Conducting now (Open or Closing — RosterStateKind.Open covers both, mirroring
        // GetRosterForSlotAsync's own collapse): a walk-in participation, matching EventDetail's flow.
        var client = await _crmClient.GetClientAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false);
        var linkedActorId = client?.LinkedActorId;

        // Already on the roster as a walk-in (e.g. added from the conduct surface before this checkout was
        // opened) — reuse that part rather than asking the aggregate to lay a second one for the same actor.
        var existingWalkIn = linkedActorId is { } known
            ? roster.Rows.FirstOrDefault(r => r.Role == ActRole.Student && r.CommitKind == CommitKind.WalkIn && r.ActorId == known)
            : null;
        if (existingWalkIn is not null)
            return ClassCheckoutSubjectResult.Resolved(ClassPaymentSubject.WalkIn(existingWalkIn.PartId));

        // No existing capability attaches an ALREADY-EXISTING, actor-less CRM client to a conducting
        // occurrence as a walk-in — only a freshly-minted DEC-057 anonymous visitor can be added that way
        // (AddAnonymousVisitorWalkInAsync), which would be a DIFFERENT client than the one picked here.
        // Documented gap: docs/ui/pages/admin/payments/checkout/spec.md.
        if (linkedActorId is not { } actorId)
            return ClassCheckoutSubjectResult.Refused("checkout.client_has_no_platform_actor");

        // DEC-147, matching the roster's own rule (owner ruling): only the class's conductor, or any Host
        // while none is named yet, may add a walk-in here.
        if (!await _attendanceClient.MayConductAsync(tenantId.Value, slotId, actor.Value, cancellationToken).ConfigureAwait(false))
            return ClassCheckoutSubjectResult.Refused("act.not_conductor");

        if (roster.OccurrenceId is not { } occurrenceId)
            return ClassCheckoutSubjectResult.Refused("schedule.slot_not_found");

        var added = await _attendanceClient
            .AddWalkInAsync(tenantId.Value, occurrenceId, actorId, actor.Value, cancellationToken)
            .ConfigureAwait(false);
        if (!added.IsSuccess)
            return ClassCheckoutSubjectResult.Refused(added.ErrorCode ?? "act.not_conductor");

        // AddWalkInAsync (RosterActionResult) carries no PartId back — re-read the roster to find the part
        // the aggregate just laid, the same way AddAnonymousVisitorWalkInAsync's own caller would use its
        // returned WalkInPartId directly had this been that path.
        var refreshed = await _attendanceClient.GetRosterForSlotAsync(tenantId.Value, slotId, cancellationToken).ConfigureAwait(false);
        var newRow = refreshed.Rows.FirstOrDefault(r => r.Role == ActRole.Student && r.CommitKind == CommitKind.WalkIn && r.ActorId == actorId);
        return newRow is not null
            ? ClassCheckoutSubjectResult.Resolved(ClassPaymentSubject.WalkIn(newRow.PartId))
            : ClassCheckoutSubjectResult.Refused("act.own_payment_only_for_walk_in");
    }

    public async Task<ClassPaymentSubject?> FindBookingSubjectAsync(TenantId tenantId, Guid slotId, Guid clientId, CancellationToken cancellationToken)
    {
        var bookings = await _bookingClient.GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        var existingBooking = bookings.FirstOrDefault(
            b => b.ClientId == clientId && string.Equals(b.Status, "Confirmed", StringComparison.OrdinalIgnoreCase));
        return existingBooking is null ? null : ClassPaymentSubject.Booking(existingBooking.Id);
    }
}
