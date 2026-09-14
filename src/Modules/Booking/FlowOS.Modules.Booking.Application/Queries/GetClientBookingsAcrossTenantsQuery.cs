// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// Cross-tenant by design (#2017) — a student's own bookings span studios; the relationship
// graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033).
public sealed record GetClientBookingsAcrossTenantsQuery(ClientId ClientId);

public sealed class GetClientBookingsAcrossTenantsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetClientBookingsAcrossTenantsQueryHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<TenantScopedBookingDto>> HandleAsync(
        GetClientBookingsAcrossTenantsQuery query,
        CancellationToken cancellationToken)
    {
        var bookings = await _repository.GetByClientAcrossTenantsAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        return bookings.Select(TenantScopedBookingDto.From).ToList();
    }
}

public sealed record TenantScopedBookingDto(
    Guid Id,
    Guid TenantId,
    Guid ClientId,
    Guid SlotId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode,
    // #5622 — non-null iff this seat was drawn from a MembershipPlan rather than paid for in money
    // (Booking.MembershipId's own doc comment). The card-facing "did you pay for this" mark needs to
    // tell that apart from a money debt without asking the Payments module at all.
    Guid? MembershipId = null)
{
    public static TenantScopedBookingDto From(Domain.Entities.Booking b) => new(
        b.Id.Value,
        b.TenantId.Value,
        b.ClientId.Value,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.CancelledAtUtc,
        b.CancellationReasonCode,
        b.MembershipId);
}
