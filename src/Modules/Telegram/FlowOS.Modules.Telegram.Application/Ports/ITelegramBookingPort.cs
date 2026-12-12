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
    // #12635 — the booking id comes from callback data, which the sender controls: the adapter cancels it only when it is this person's own booking, and answers NotFound otherwise.
    Task<TelegramBookingResult> CancelBookingAsync(TenantId tenantId, PlatformActorId actorId, Guid bookingId, CancellationToken cancellationToken);
    // DEC-338 (#7627) — «Взяти місце»: the entry id comes from callback data, so the adapter accepts it only for this person's own promoted entry (NotFound otherwise).
    Task<TelegramBookingResult> AcceptPromotionAsync(TenantId tenantId, PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TelegramBookingDto>> GetUpcomingBookingsAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
}

public enum TelegramBookingOutcome
{
    Confirmed,
    Cancelled,
    // DEC-274 item 2 (#7474): cancelled after the window — allowed, the payment is kept.
    CancelledWithoutRefund,
    // D52-X70 (#12332): the payment is kept because the booking was moved after the deadline — the reply names that, not the window.
    CancelledMovedLate,
    ClassFull,
    AlreadyBooked,
    // Left once the class has begun: there is no seat to release.
    ClassStarted,
    NotFound,

    // The domain said no, for a reason this port does not have a word for (#2708). The adapter names the
    // three refusals it knows; Booking throws eleven, and every invariant added later will be a twelfth.
    // Without this, the twelfth escaped into a bot webhook Telegram retries forever.
    Refused,

    // DEC-338 (#7627): appended — the outcome is not persisted, but the habit is the same.
    PromotionAccepted,
    PromotionGone,
}

public sealed record TelegramBookingResult(TelegramBookingOutcome Outcome, Guid? BookingId = null, TelegramBookingPayment? Payment = null);

// #6336 — a confirmed booking that the studio's payment-timing policy routes to an online checkout. Null on
// the result means nothing is owed online (a free class, a membership seat, policy Off, no rail) OR the
// checkout could not be opened — the booking stands either way, book-then-pay. `Required` distinguishes the
// studio's prepay policy from an offered choice, because the two are worded differently to the person.
public sealed record TelegramBookingPayment(string CheckoutUrl, bool Required);

public sealed record TelegramBookingDto(
    Guid BookingId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    string Status);
