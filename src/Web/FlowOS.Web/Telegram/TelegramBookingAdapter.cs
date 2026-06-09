using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;

namespace FlowOS.Web.Telegram;

internal sealed class TelegramBookingAdapter : ITelegramBookingPort
{
    private static readonly TimeSpan DefaultCancellationWindow = TimeSpan.FromHours(24);

    private readonly CreateBookingHandler _createBooking;
    private readonly CancelBookingHandler _cancelBooking;
    private readonly GetClientBookingsQueryHandler _getClientBookings;
    private readonly IBookingRepository _bookingRepository;
    private readonly IScheduleSlotRepository _slotRepository;

    public TelegramBookingAdapter(
        CreateBookingHandler createBooking,
        CancelBookingHandler cancelBooking,
        GetClientBookingsQueryHandler getClientBookings,
        IBookingRepository bookingRepository,
        IScheduleSlotRepository slotRepository)
    {
        _createBooking = createBooking;
        _cancelBooking = cancelBooking;
        _getClientBookings = getClientBookings;
        _bookingRepository = bookingRepository;
        _slotRepository = slotRepository;
    }

    public async Task<TelegramBookingResult> RequestBookingAsync(
        TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken);
        if (slot is null)
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        try
        {
            var dto = await _createBooking.HandleAsync(
                new CreateBookingCommand(tenantId, new ClientId(clientId), new SlotId(slotId), slot.Capacity, TenantSuspended: false),
                cancellationToken);
            return new TelegramBookingResult(TelegramBookingOutcome.Confirmed, dto.Id);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.class_is_full")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.ClassFull);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.already_booked")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.AlreadyBooked);
        }
    }

    public async Task<TelegramBookingResult> CancelBookingAsync(
        TenantId tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _bookingRepository.FindAsync(new BookingId(bookingId), tenantId, cancellationToken);
        if (booking is null)
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        var slot = await _slotRepository.FindAsync(new ScheduleSlotId(booking.SlotId.Value), tenantId, cancellationToken);
        var classStartUtc = slot?.TimeRange.StartUtc ?? DateTimeOffset.UtcNow;

        try
        {
            await _cancelBooking.HandleAsync(
                new CancelBookingCommand(tenantId, new BookingId(bookingId), classStartUtc, DefaultCancellationWindow, "client_request"),
                cancellationToken);
            return new TelegramBookingResult(TelegramBookingOutcome.Cancelled);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.cancellation_window_closed")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.CancellationWindowClosed);
        }
    }

    public async Task<IReadOnlyList<TelegramBookingDto>> GetUpcomingBookingsAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var result = await _getClientBookings.HandleAsync(
            new GetClientBookingsQuery(tenantId, new ClientId(clientId), new PageRequest(0, 20)),
            cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var upcoming = result.Items
            .Where(b => b.Status != "Cancelled")
            .ToList();

        // Enrich with slot titles via slot repository; on miss, use slot ID as fallback
        var enriched = new List<TelegramBookingDto>(upcoming.Count);
        foreach (var b in upcoming)
        {
            var slot = await _slotRepository.FindAsync(new ScheduleSlotId(b.SlotId), tenantId, cancellationToken);
            if (slot is not null && slot.TimeRange.StartUtc < now)
                continue;

            enriched.Add(new TelegramBookingDto(
                b.Id,
                slot?.Title ?? b.SlotId.ToString(),
                slot?.TimeRange.StartUtc ?? DateTimeOffset.MinValue,
                b.Status));
        }

        return enriched;
    }
}
