// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// A row of the «Бронювання» cell (#2536): a booking with the client NAMED and the class it is for
// resolved. Booking owns a ClientId and a SlotId and neither a name nor a class title — CRM and Scheduling
// do — so the reads are composed in the Web layer (#1904).
// #5700 — ClassEndUtc is the class's actual end, not derived from ClassStartUtc: canon §6c places the
// past-mark boundary at the END (a class in progress is still the most present thing in the feed), and a
// row whose slot was deleted must say so by leaving this null rather than inventing an end from the request
// time — the booking row it fed (retired with the «Бронювання» cell, D52-E14).
// #6294 — ClientId is null for a venue-less booking (its subject is a platform actor, carried in
// ClientActorId), and TenantId names the studio the booking belongs to — null for a venue-less one. The
// Host facet's rows all share the caller's tenant; the Teacher facet's span studios, so the row carries it.
public sealed record TenantBookingView(
    Guid BookingId,
    Guid? ClientId,
    Guid SlotId,
    string? ClientDisplayName,
    string? ClassTitle,
    DateTimeOffset? ClassStartUtc,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ClassEndUtc = null,
    // #5698 — the client's platform actor, when linked, so the Web layer can resolve their face
    // (IPersonAvatarClient.GetManyAsync). Null for an unregistered/walk-in client, same as ClientDto's own.
    Guid? ClientActorId = null,
    Guid? TenantId = null,
    // #6314 — what the detail sheet needs to answer "what is it for, who made it, what happened to it":
    // the booking's own timeline, the slot's hall/instructor/price, and the CRM client (contact + the id
    // ClientDetail opens by). Client is null for a venue-less booking, whose subject is not a CRM client.
    DateTimeOffset? ConfirmedAtUtc = null,
    DateTimeOffset? CancelledAtUtc = null,
    string? CancellationReasonCode = null,
    string? HallName = null,
    string? InstructorDisplayName = null,
    long? PriceKopecks = null,
    FlowOS.Modules.CRM.Application.Queries.ClientDto? Client = null);

// #6311 — what the class sheet needs to decide whether a venue-less row offers «Скасувати».
public readonly record struct VenuelessCancelEligibility(bool IsSlotOwner, TimeSpan CancellationWindow);

public interface IBookingAdminClient
{
    // The «Бронювання» cell's window (#2536): every booking of the studio's classes STARTING in [from, to],
    // any status, with the client and the class named. #6294 — windowed on the class time, not the request
    // time: the row already sits at the class time, and the Teacher facet can only window that way (owner
    // ruling on #6294 Q3: the two facets are consistent).
    Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #6294 — the Teacher facet's «Бронювання»: every booking of the classes the teacher OWNS (venue-less,
    // hoteling) or LEADS inside a studio, starting in [from, to], any status. Never the studio's whole book.
    Task<IReadOnlyList<TenantBookingView>> GetForTeacherInWindowAsync(PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // Cancel a booking, asking the caller ONLY for the reason (#2536).
    //
    // The retired /admin/bookings form collected classStartUtc and cancellationWindowHours as fields the
    // OPERATOR typed — the very two values Booking.Cancel checks its deadline against
    // (classStartUtc - cancellationWindow). Supplying both sides of an invariant to the person it
    // constrains is not a gate: type a class-start far enough ahead, or a window of zero, and the check
    // always passes.
    //
    // Neither value is the operator's to give: the class start is a FACT OF THE SLOT (the system knows it),
    // and the window is a STUDIO POLICY. So this resolves the start from Scheduling and reads the window
    // from the studio's own tenant setting (#5621 — ITenantStatusQuery.GetCancellationWindowHoursAsync),
    // the same setting the Telegram path reads, rather than a literal repeated per caller.
    // #3082 — the overload that TOOK `classStartUtc` and `cancellationWindow` from its caller is gone, not
    // deprecated. It had no production caller left (only test stubs throwing NotSupportedException), and
    // leaving an unsafe shape available is how the HTTP endpoint came to use it in the first place: the
    // safe path above was written for the admin form and the dangerous one stayed reachable beside it.
    Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken);

    // #4344/#5621 — the window this client passes to CancelBookingCommand, exposed so the class sheet can
    // withhold the key when Booking.Cancel would refuse it, by asking this value rather than re-typing a
    // literal. That the AGGREGATE owns the deadline (#2536, above) is why the operator no longer TYPES
    // it — it was never a reason for the sheet to offer the key regardless of it. Now the studio's own
    // setting (#5621), not a shared constant, so it is asked per tenant rather than read as a property.
    Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #6311 — a venue-less booking has no studio, so neither the cancel nor its window can be asked of a
    // tenant. The authority is the OWNER of the booking's slot (SlotOwner.Practitioner), and the window is
    // that teacher's own setting (PractitionerProfile.CancellationWindowHours).
    // Eligibility is the sheet's read: is this viewer the slot's owner, and what is their window.
    // A slot that does not exist, has a studio, or belongs to someone else all answer IsSlotOwner = false —
    // the sheet withholds the key, and CancelVenuelessBookingAsync below refuses the same cases on its own.
    Task<VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken);
    Task CancelVenuelessBookingAsync(PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken);

    Task<PagedResult<BookingDto>> GetClientBookingsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
    Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken);
    Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);

    // #2278 — the confirmed roster for a slot, used to pre-populate ActOccurrence Pending parts at Open.
    Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}
