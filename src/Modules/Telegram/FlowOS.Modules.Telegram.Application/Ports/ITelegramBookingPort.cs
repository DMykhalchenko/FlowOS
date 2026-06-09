using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramBookingPort
{
    Task<TelegramBookingResult> RequestBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken);
    Task<TelegramBookingResult> CancelBookingAsync(TenantId tenantId, Guid bookingId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TelegramBookingDto>> GetUpcomingBookingsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
}

public enum TelegramBookingOutcome
{
    Confirmed,
    Cancelled,
    ClassFull,
    AlreadyBooked,
    CancellationWindowClosed,
    NotFound,
}

public sealed record TelegramBookingResult(TelegramBookingOutcome Outcome, Guid? BookingId = null);

public sealed record TelegramBookingDto(
    Guid BookingId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    string Status);
