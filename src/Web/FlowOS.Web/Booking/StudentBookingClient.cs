using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

public sealed record EnrichedBookingDto(
    Guid BookingId,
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
    Task<PagedResult<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        TenantId tenantId, ClientId clientId, int page, CancellationToken cancellationToken);

    Task<PagedResult<EnrichedBookingDto>> GetBookingHistoryAsync(
        TenantId tenantId, ClientId clientId, int page, CancellationToken cancellationToken);
}

public sealed class StudentBookingClient : IStudentBookingClient
{
    private const int PageSize = 20;

    private readonly GetClientBookingsQueryHandler _bookings;
    private readonly IScheduleSlotRepository _slots;

    public StudentBookingClient(GetClientBookingsQueryHandler bookings, IScheduleSlotRepository slots)
    {
        _bookings = bookings;
        _slots = slots;
    }

    public async Task<PagedResult<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        TenantId tenantId, ClientId clientId, int page, CancellationToken cancellationToken)
    {
        var paged = await _bookings.HandleAsync(
            new GetClientBookingsQuery(tenantId, clientId, PageRequest.Of(page, PageSize)),
            cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(tenantId, paged.Items, cancellationToken).ConfigureAwait(false);
        var upcoming = enriched.Where(b => b.Status == "Confirmed" && b.StartUtc >= now).ToList();
        return PagedResult<EnrichedBookingDto>.From(upcoming, upcoming.Count, PageRequest.Of(page, PageSize));
    }

    public async Task<PagedResult<EnrichedBookingDto>> GetBookingHistoryAsync(
        TenantId tenantId, ClientId clientId, int page, CancellationToken cancellationToken)
    {
        var paged = await _bookings.HandleAsync(
            new GetClientBookingsQuery(tenantId, clientId, PageRequest.Of(page, PageSize)),
            cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(tenantId, paged.Items, cancellationToken).ConfigureAwait(false);
        var history = enriched.Where(b => b.Status == "Cancelled" || b.StartUtc < now).ToList();
        return PagedResult<EnrichedBookingDto>.From(history, history.Count, PageRequest.Of(page, PageSize));
    }

    private async Task<List<EnrichedBookingDto>> EnrichAsync(
        TenantId tenantId, IReadOnlyList<BookingDto> bookings, CancellationToken cancellationToken)
    {
        var result = new List<EnrichedBookingDto>(bookings.Count);
        foreach (var b in bookings)
        {
            var slot = await _slots.FindAsync(new ScheduleSlotId(b.SlotId), tenantId, cancellationToken).ConfigureAwait(false);
            result.Add(new EnrichedBookingDto(
                b.Id,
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
