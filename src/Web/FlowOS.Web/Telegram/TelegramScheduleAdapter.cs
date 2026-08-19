// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Telegram.Application.Ports;

namespace FlowOS.Web.Telegram;

internal sealed class TelegramScheduleAdapter : ITelegramSchedulePort
{
    private readonly GetAvailableSlotsHandler _slotsHandler;
    private readonly IBookingRepository _bookingRepository;

    public TelegramScheduleAdapter(GetAvailableSlotsHandler slotsHandler, IBookingRepository bookingRepository)
    {
        _slotsHandler = slotsHandler;
        _bookingRepository = bookingRepository;
    }

    public async Task<IReadOnlyList<TelegramSlotDto>> GetUpcomingSlotsAsync(
        TenantId tenantId,
        CancellationToken cancellationToken)
    {
        var from = DateTimeOffset.UtcNow;
        var to = from.AddDays(7);

        var slots = await _slotsHandler.HandleAsync(
            new GetAvailableSlotsQuery(tenantId, from, to),
            slotId => _bookingRepository.CountConfirmedForSlotAsync(
                tenantId,
                new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId),
                cancellationToken),
            cancellationToken);

        return slots.Select(s => new TelegramSlotDto(s.Id, s.Title, s.StartUtc, s.EndUtc, s.Available))
            .ToList();
    }
}
