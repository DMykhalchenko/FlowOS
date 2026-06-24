using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// The view model for the event-detail surface (T1a): scheduling-owned slot detail (GetEventDetail,
// #1647) stitched with the studio name and the Booking-owned confirmed count.
public sealed record EventDetailViewModel(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string InstructorDisplayName,
    int Capacity,
    int Booked,
    string Status)
{
    public int Remaining => Math.Max(0, Capacity - Booked);
    public bool IsFull => Capacity > 0 && Booked >= Capacity;
}

public interface IEventDetailClient
{
    Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken);
}

public sealed class EventDetailClient : IEventDetailClient
{
    private readonly GetEventDetailHandler _detail;
    private readonly IBookingRepository _bookings;
    private readonly ITenantRepository _tenants;

    public EventDetailClient(GetEventDetailHandler detail, IBookingRepository bookings, ITenantRepository tenants)
    {
        _detail = detail;
        _bookings = bookings;
        _tenants = tenants;
    }

    public async Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken)
    {
        var detail = await _detail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return null;

        var tenantId = new TenantId(detail.TenantId);
        var booked = await _bookings
            .CountConfirmedForSlotAsync(tenantId, new SlotId(slotId), cancellationToken)
            .ConfigureAwait(false);
        var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return new EventDetailViewModel(
            detail.SlotId,
            detail.Title,
            detail.StartUtc,
            detail.EndUtc,
            tenant?.Name ?? string.Empty,
            detail.InstructorDisplayName,
            detail.Capacity,
            booked,
            detail.Status);
    }
}
