using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

public sealed record EnrichedBookingDto(
    Guid BookingId,
    Guid TenantId,
    string TenantName,
    Guid SlotId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Status,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode);

public interface IStudentBookingClient
{
    // Cross-tenant by design (#2017) — a student's bookings span studios (mirrors the
    // student feed, DEC-031/033). ClientId is the student's own actor id.
    Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        ClientId clientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        ClientId clientId, CancellationToken cancellationToken);
}

public sealed class StudentBookingClient : IStudentBookingClient
{
    private readonly GetClientBookingsAcrossTenantsQueryHandler _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly ITenantRepository _tenants;

    public StudentBookingClient(
        GetClientBookingsAcrossTenantsQueryHandler bookings,
        IScheduleSlotRepository slots,
        ITenantRepository tenants)
    {
        _bookings = bookings;
        _slots = slots;
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        ClientId clientId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(clientId, cancellationToken).ConfigureAwait(false);
        return enriched.Where(b => b.Status == "Confirmed" && b.StartUtc >= now)
            .OrderBy(b => b.StartUtc)
            .ToList();
    }

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        ClientId clientId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(clientId, cancellationToken).ConfigureAwait(false);
        return enriched.Where(b => b.Status == "Cancelled" || b.StartUtc < now)
            .OrderByDescending(b => b.StartUtc)
            .ToList();
    }

    private async Task<List<EnrichedBookingDto>> EnrichAsync(ClientId clientId, CancellationToken cancellationToken)
    {
        var bookings = await _bookings.HandleAsync(
            new GetClientBookingsAcrossTenantsQuery(clientId), cancellationToken).ConfigureAwait(false);

        var tenantNames = new Dictionary<Guid, string>();
        var result = new List<EnrichedBookingDto>(bookings.Count);
        foreach (var b in bookings)
        {
            var tenantId = new TenantId(b.TenantId);
            if (!tenantNames.TryGetValue(b.TenantId, out var tenantName))
            {
                var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
                tenantName = tenant?.Name ?? string.Empty;
                tenantNames[b.TenantId] = tenantName;
            }

            var slot = await _slots.FindAsync(new ScheduleSlotId(b.SlotId), tenantId, cancellationToken).ConfigureAwait(false);
            result.Add(new EnrichedBookingDto(
                b.Id,
                b.TenantId,
                tenantName,
                b.SlotId,
                slot?.Title ?? "Class",
                slot?.TimeRange.StartUtc ?? DateTimeOffset.MinValue,
                slot?.TimeRange.EndUtc ?? DateTimeOffset.MinValue,
                b.Status,
                b.ConfirmedAtUtc,
                b.CancelledAtUtc,
                b.CancellationReasonCode));
        }
        return result;
    }
}
