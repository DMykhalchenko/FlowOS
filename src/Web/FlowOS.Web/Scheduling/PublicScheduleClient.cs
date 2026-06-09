using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

public sealed record PublicSlotDetail(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available,
    string StudioName,
    TenantId TenantId);

public sealed record StudioNapProfile(
    string Name,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl);

public interface IPublicScheduleClient
{
    Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
        string tenantSlug, CancellationToken cancellationToken);

    Task<PublicSlotDetail?> GetSlotDetailAsync(
        string tenantSlug, Guid slotId, CancellationToken cancellationToken);

    Task<StudioNapProfile?> GetStudioNapProfileAsync(
        string tenantSlug, CancellationToken cancellationToken);
}

public sealed class PublicScheduleClient : IPublicScheduleClient
{
    private readonly ITenantRepository _tenants;
    private readonly GetAvailableSlotsHandler _getSlots;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;

    public PublicScheduleClient(
        ITenantRepository tenants,
        GetAvailableSlotsHandler getSlots,
        IBookingRepository bookings,
        IScheduleSlotRepository slots)
    {
        _tenants = tenants;
        _getSlots = getSlots;
        _bookings = bookings;
        _slots = slots;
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

    public async Task<PublicSlotDetail?> GetSlotDetailAsync(
        string tenantSlug, Guid slotId, CancellationToken cancellationToken)
    {
        var tenant = await _tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        var slot = await _slots.FindAsync(new ScheduleSlotId(slotId), tenant.Id, cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Status != FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen)
            return null;

        var confirmed = await _bookings.CountConfirmedForSlotAsync(tenant.Id, new SlotId(slotId), cancellationToken).ConfigureAwait(false);
        var available = Math.Max(0, slot.Capacity - confirmed);

        return new PublicSlotDetail(slot.Id.Value, slot.Title, slot.TimeRange.StartUtc, slot.TimeRange.EndUtc, slot.Capacity, available, tenant.Name, tenant.Id);
    }

    public async Task<StudioNapProfile?> GetStudioNapProfileAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        var tenant = await _tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        return new StudioNapProfile(
            tenant.Name,
            tenant.StreetAddress,
            tenant.AddressLocality,
            tenant.Telephone,
            tenant.GoogleBusinessProfileUrl);
    }
}
