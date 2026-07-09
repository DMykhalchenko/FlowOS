using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

public interface IBookingAdminClient
{
    Task<PagedResult<BookingDto>> GetClientBookingsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
    Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken);
    Task<BookingDto> CancelBookingAsync(TenantId tenantId, Guid bookingId, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode, CancellationToken cancellationToken);
    Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);

    // #2278 — the confirmed roster for a slot, used to pre-populate ActOccurrence Pending parts at Open.
    Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}

public sealed class BookingAdminClient : IBookingAdminClient
{
    private readonly GetClientBookingsQueryHandler _getBookings;
    private readonly CreateBookingHandler _create;
    private readonly CancelBookingHandler _cancel;
    private readonly GetClassAvailabilityQueryHandler _availability;
    private readonly GetSlotBookingsQueryHandler _slotBookings;
    private readonly IBookingRepository _bookingRepository;

    public BookingAdminClient(
        GetClientBookingsQueryHandler getBookings,
        CreateBookingHandler create,
        CancelBookingHandler cancel,
        GetClassAvailabilityQueryHandler availability,
        GetSlotBookingsQueryHandler slotBookings,
        IBookingRepository bookingRepository)
    {
        _getBookings = getBookings;
        _create = create;
        _cancel = cancel;
        _availability = availability;
        _slotBookings = slotBookings;
        _bookingRepository = bookingRepository;
    }

    public Task<PagedResult<BookingDto>> GetClientBookingsAsync(
        TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
        => _getBookings.HandleAsync(
            new GetClientBookingsQuery(tenantId, new ClientId(clientId), PageRequest.Of(page, pageSize)),
            cancellationToken);

    public Task<BookingDto> CreateBookingAsync(
        TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
        => _create.HandleAsync(
            new CreateBookingCommand(tenantId, new ClientId(clientId), new SlotId(slotId), slotCapacity, TenantSuspended: false),
            cancellationToken);

    public Task<BookingDto> CancelBookingAsync(
        TenantId tenantId, Guid bookingId, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode, CancellationToken cancellationToken)
        => _cancel.HandleAsync(
            new CancelBookingCommand(tenantId, new BookingId(bookingId), classStartUtc, cancellationWindow, reasonCode),
            cancellationToken);

    public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(
        TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        => _availability.HandleAsync(
            new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(slotId)),
            id => _bookingRepository.CountConfirmedForSlotAsync(tenantId, new SlotId(id), cancellationToken),
            cancellationToken);

    public Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(
        TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        => _slotBookings.HandleAsync(new GetSlotBookingsQuery(tenantId, new SlotId(slotId)), cancellationToken);
}
