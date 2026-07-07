using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

public interface IScheduleAdminClient
{
    Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken);
    Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}

public sealed class ScheduleAdminClient : IScheduleAdminClient
{
    private readonly GetTenantScheduleQueryHandler _getSlots;
    private readonly GetHallsHandler _getHalls;
    private readonly CreateScheduleSlotHandler _create;
    private readonly CreateSlotSeriesHandler _createSeries;
    private readonly OpenSlotForBookingHandler _open;
    private readonly CancelSlotHandler _cancel;
    private readonly GetClassAvailabilityQueryHandler _availability;
    private readonly IBookingRepository _bookingRepository;

    public ScheduleAdminClient(
        GetTenantScheduleQueryHandler getSlots,
        GetHallsHandler getHalls,
        CreateScheduleSlotHandler create,
        CreateSlotSeriesHandler createSeries,
        OpenSlotForBookingHandler open,
        CancelSlotHandler cancel,
        GetClassAvailabilityQueryHandler availability,
        IBookingRepository bookingRepository)
    {
        _getSlots = getSlots;
        _getHalls = getHalls;
        _create = create;
        _createSeries = createSeries;
        _open = open;
        _cancel = cancel;
        _availability = availability;
        _bookingRepository = bookingRepository;
    }

    public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => _getSlots.HandleAsync(new GetTenantScheduleQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken);

    public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _getHalls.HandleAsync(new GetHallsQuery(tenantId), cancellationToken);

    public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateScheduleSlotCommand(tenantId, title, startUtc, endUtc, capacity, HallId: hallId is null ? null : new HallId(hallId.Value), Discipline: discipline, PriceKopecks: priceKopecks), cancellationToken);

    public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken)
        => _createSeries.HandleAsync(new CreateSlotSeriesCommand(tenantId, title, startUtc, endUtc, capacity, frequency, untilUtc, occurrenceCount, HallId: hallId is null ? null : new HallId(hallId.Value), Discipline: discipline, PriceKopecks: priceKopecks), cancellationToken);

    public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        => _open.HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotId)), cancellationToken);

    public Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
        => _cancel.HandleAsync(new CancelSlotCommand(tenantId, new ScheduleSlotId(slotId), reasonCode), cancellationToken);

    public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        => _availability.HandleAsync(
            new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(slotId)),
            id => _bookingRepository.CountConfirmedForSlotAsync(tenantId, new SlotId(id), cancellationToken),
            cancellationToken);
}
