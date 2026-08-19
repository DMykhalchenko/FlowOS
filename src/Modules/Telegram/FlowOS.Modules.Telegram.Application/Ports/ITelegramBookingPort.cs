// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Ports;

// Takes the PERSON, not their CRM client (#2671). Booking is still client-scoped — that has not changed —
// but resolving the person to a client is the ADAPTER's job, on the Web side where CRM may be referenced.
// A person is the thing this module actually has; a client is a fact about one studio's relationship with
// them, and demanding it up front is what made a teacher unbindable in the first place.
public interface ITelegramBookingPort
{
    Task<TelegramBookingResult> RequestBookingAsync(TenantId tenantId, PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken);
    Task<TelegramBookingResult> CancelBookingAsync(TenantId tenantId, Guid bookingId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TelegramBookingDto>> GetUpcomingBookingsAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
}

public enum TelegramBookingOutcome
{
    Confirmed,
    Cancelled,
    ClassFull,
    AlreadyBooked,
    CancellationWindowClosed,
    NotFound,

    // The domain said no, for a reason this port does not have a word for (#2708). The adapter names the
    // three refusals it knows; Booking throws eleven, and every invariant added later will be a twelfth.
    // Without this, the twelfth escaped into a bot webhook Telegram retries forever.
    Refused,
}

public sealed record TelegramBookingResult(TelegramBookingOutcome Outcome, Guid? BookingId = null);

public sealed record TelegramBookingDto(
    Guid BookingId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    string Status);
