using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

public interface IPublicScheduleClient
{
    Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
        string tenantSlug, CancellationToken cancellationToken);
}

public sealed class PublicScheduleClient : IPublicScheduleClient
{
    private readonly ITenantRepository _tenants;
    private readonly GetAvailableSlotsHandler _getSlots;
    private readonly IBookingRepository _bookings;

    public PublicScheduleClient(
        ITenantRepository tenants,
        GetAvailableSlotsHandler getSlots,
        IBookingRepository bookings)
    {
        _tenants = tenants;
        _getSlots = getSlots;
        _bookings = bookings;
    }

    public async Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        var tenant = await _tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return (null, []);

        var now = DateTimeOffset.UtcNow;
        var slots = await _getSlots.HandleAsync(
            new GetAvailableSlotsQuery(tenant.Id, now, now.AddDays(14)),
            id => _bookings.CountConfirmedForSlotAsync(tenant.Id, new SlotId(id), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        return (tenant.Name, slots);
    }
}
