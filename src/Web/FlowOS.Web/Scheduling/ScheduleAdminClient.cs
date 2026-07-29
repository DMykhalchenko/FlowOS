using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

public interface IScheduleAdminClient
{
    Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class);
    // Edit-form prefill (#2173): the editable field set of one slot, tenant-scoped; null when not found.
    Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
    // #3330 — eventType null = leave the stored type unchanged (matches instructorId's convention below).
    Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null);
    Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken);
    Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);

    // The «Заняття» cell's window (#2532): every slot starting in [from, to], ANY status — drafts included,
    // which is the point: a draft class is invisible in the feed today.
    Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #2095 — uploads the class cover image via FlowOS.Media.MediaUploadService (same shape as
    // IHostCalendarClient.UploadHallPhotoAsync) and returns the media URL to carry into
    // CreateSlotAsync/UpdateSlotAsync/CreateSlotSeriesAsync.
    Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken);
}

public sealed class ScheduleAdminClient : IScheduleAdminClient
{
    private readonly GetTenantScheduleQueryHandler _getSlots;
    private readonly GetTenantSlotsInWindowQueryHandler _getSlotsInWindow;
    private readonly GetHallsHandler _getHalls;
    private readonly CreateScheduleSlotHandler _create;
    private readonly CreateSlotSeriesHandler _createSeries;
    private readonly OpenSlotForBookingHandler _open;
    private readonly CancelSlotHandler _cancel;
    private readonly UpdateScheduleSlotHandler _update;
    private readonly GetSlotForEditHandler _getForEdit;
    private readonly GetClassAvailabilityQueryHandler _availability;
    private readonly IBookingRepository _bookingRepository;
    private readonly MediaUploadService _uploads;

    public ScheduleAdminClient(
        GetTenantScheduleQueryHandler getSlots,
        GetTenantSlotsInWindowQueryHandler getSlotsInWindow,
        GetHallsHandler getHalls,
        CreateScheduleSlotHandler create,
        CreateSlotSeriesHandler createSeries,
        OpenSlotForBookingHandler open,
        CancelSlotHandler cancel,
        UpdateScheduleSlotHandler update,
        GetSlotForEditHandler getForEdit,
        GetClassAvailabilityQueryHandler availability,
        IBookingRepository bookingRepository,
        MediaUploadService uploads)
    {
        _getSlots = getSlots;
        _getSlotsInWindow = getSlotsInWindow;
        _getHalls = getHalls;
        _create = create;
        _createSeries = createSeries;
        _open = open;
        _cancel = cancel;
        _update = update;
        _getForEdit = getForEdit;
        _availability = availability;
        _bookingRepository = bookingRepository;
        _uploads = uploads;
    }

    public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => _getSlots.HandleAsync(new GetTenantScheduleQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken);

    public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _getHalls.HandleAsync(new GetHallsQuery(tenantId), cancellationToken);

    public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class)
        => _create.HandleAsync(new CreateScheduleSlotCommand(tenantId, title, startUtc, endUtc, capacity, discipline, InstructorId: ToInstructorId(instructorId), HallId: hallId is null ? null : new HallId(hallId.Value), PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl, EventType: eventType), cancellationToken);

    public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        => _getForEdit.HandleAsync(new GetSlotForEditQuery(tenantId, new ScheduleSlotId(slotId)), cancellationToken);

    public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null)
        => _update.HandleAsync(new UpdateScheduleSlotCommand(tenantId, new ScheduleSlotId(slotId), title, startUtc, endUtc, capacity, HallId: hallId is null ? null : new HallId(hallId.Value), Discipline: discipline, PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl, InstructorId: ToInstructorId(instructorId), EventType: eventType), cancellationToken);

    public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken)
        => _createSeries.HandleAsync(new CreateSlotSeriesCommand(tenantId, title, startUtc, endUtc, capacity, frequency, discipline, untilUtc, occurrenceCount, InstructorId: ToInstructorId(instructorId), HallId: hallId is null ? null : new HallId(hallId.Value), PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl), cancellationToken);

    // #3261 — the form carries the instructor as a plain Guid (the Web layer holds no Scheduling ids);
    // wrap it at the boundary. Null means "no instructor named", which the domain still allows: the
    // requirement is a Web-layer rule, InstructorId stays nullable on ScheduleSlot.
    private static StudioInstructorId? ToInstructorId(Guid? instructorId)
        => instructorId is { } id ? new StudioInstructorId(id) : null;

    // #2095 — mirrors IHostCalendarClient.UploadHallPhotoAsync exactly: buffer the stream, upload via
    // MediaUploadService, return the media URL for the caller to carry into the create/update commands.
    public async Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await _uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            MediaScope.ForTenant(tenantId),
            cancellationToken).ConfigureAwait(false);
        return $"/media/{mediaRef}";
    }

    public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => _getSlotsInWindow.HandleAsync(new GetTenantSlotsInWindowQuery(tenantId, from, to), cancellationToken);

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
