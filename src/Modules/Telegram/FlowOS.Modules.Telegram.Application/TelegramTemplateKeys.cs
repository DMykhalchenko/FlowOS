// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

public static class TelegramTemplateKeys
{
    public const string StartOnboardingPrompt = "telegram.command.start.onboarding_prompt";
    public const string StartWelcomeBack = "telegram.command.start.welcome_back";
    public const string StartRevoked = "telegram.command.start.revoked";

    // #2570 — the deep link worked: this Telegram account is now bound to a real person, and from this
    // moment a notification actually has somewhere to land. Distinct from the onboarding prompt, which
    // greets someone whose binding is still Pending and therefore still receives nothing.
    public const string StartLinked = "telegram.command.start.linked";

    // #4503 — a group's /start must not bind the group as anyone's private notification chat; this is
    // what it says instead, to whoever typed it there.
    public const string StartWrongChatType = "telegram.command.start.wrong_chat_type";

    // #4788 — a contact share is the one free evidence that a phone number belongs to a person, and the
    // person who shared it must be told which way it went. Silence on a share they made ON PURPOSE, to
    // verify, is indistinguishable from a broken feature, and they will retry into the same silence.
    public const string PhoneVerified = "telegram.phone.verified";
    public const string PhoneVerificationFailed = "telegram.phone.verification_failed";

    public const string ScheduleUpcomingSlots = "telegram.schedule.upcoming_slots";
    public const string ScheduleNoSlots = "telegram.schedule.no_slots";

    public const string BookingConfirmed = "telegram.booking.confirmed";
    // #5623 / D52-P8 — the reminder 24 and 2 hours before a class, carrying «Де» (hall · address · its clarification) where it is known.
    public const string BookingReminderUpcoming = "telegram.booking.reminder.upcoming";
    // #6336 — the same confirmation carrying the online checkout link, split by the studio's policy:
    // Required (prepay) versus Optional (pay now or at the studio).
    public const string BookingPaymentRequired = "telegram.booking.payment_required";
    public const string BookingPaymentOffered = "telegram.booking.payment_offered";
    // #3645 — the studio side of the same event: addressed to the instructor/host, not the client.
    public const string BookingHostNotified = "telegram.booking.host_notified";
    // #3871 — the studio side of BookingCancelled, split by what actually happened. Distinct from
    // BookingCancelled below, which is the CLIENT's own confirmation that their cancellation went through.
    public const string BookingHostCancelled = "telegram.booking.host_cancelled";
    public const string BookingHostSeatReleased = "telegram.booking.host_seat_released";
    public const string SeekMatch = "seek.match";
    // D52-X63u (#12320) — the Telegram of a «Шукаю зал» request: a fitting hall exists / a host offered one. Same strings as the push keys they share a switch with.
    public const string HallSeek = "seek.hall";
    public const string HallSeekOffer = "seek.hall_offer";
    // #6553 — the participant's own half of BookingCancelled: told when someone ELSE (a studio or a
    // venue-less event's teacher) cancels a booking that was theirs. Distinct from BookingCancelled below,
    // which is the CLIENT's own confirmation that THEIR OWN cancellation went through.
    public const string BookingParticipantCancelled = "telegram.booking.participant_cancelled";
    // #7902 — told to everyone booked into a class that was moved from a hall to online.
    public const string BookingTransferProposed = "telegram.booking.transfer_proposed";
    public const string ClassMovedOnline = "telegram.booking.class_moved_online";
    public const string LeaderReplaced = "telegram.booking.leader_replaced";
    // #6126 — the roster analogue of the two booking-host keys above: a host-added walk-in with a phone
    // number, told to the studio side.
    public const string AttendanceHostRegisteredParticipant = "telegram.attendance.host_registered_participant";
    // #3872 — the money side of the same studio picture: a client paid. One key for all four settlement
    // routes (card, Monobank, in-person terminal, hand-recorded cash) — the host cares that money arrived,
    // not by which rail.
    public const string PaymentHostReceived = "telegram.payment.host_received";
    // #5886 — the mirror-image alert: money the studio holds is owed back to the payer.
    public const string PaymentHostRefundOwed = "telegram.payment.host_refund_owed";

    // DEC-339 item 3 (#7628) — the notice `platform.tenant.suspended` found by the resolver's one `telegram.` prefix step.
    public const string TenantSuspended = "telegram.platform.tenant.suspended";
    public const string BookingClassFull = "telegram.booking.class_full";
    public const string BookingAlreadyBooked = "telegram.booking.already_booked";
    public const string BookingCancelled = "telegram.booking.cancelled";

    // DEC-338 / D42-T1 (#7627) — a cancel is a second step: the question and the two buttons under it, and the label of the button that opens it.
    public const string BookingCancelConfirm = "telegram.booking.cancel_confirm";
    public const string BookingCancelKept = "telegram.booking.cancel_kept";
    public const string ButtonCancelBooking = "telegram.button.cancel_booking";
    public const string ButtonYesCancel = "telegram.button.yes_cancel";
    public const string ButtonNo = "telegram.button.no";

    // DEC-338 (#7627) — the promoted-from-waitlist notice: take the seat, or find the way there; and what the bot answers to the first.
    public const string ButtonTakeSeat = "telegram.button.take_seat";
    public const string ButtonRoute = "telegram.button.route";
    // #10533 — opens the personal page of the booking.
    public const string ButtonMyBooking = "telegram.button.my_booking";
    public const string WaitlistSeatTaken = "telegram.waitlist.seat_taken";
    public const string WaitlistOfferGone = "telegram.waitlist.offer_gone";
    public const string BookingCancellationClosed = "telegram.booking.cancellation_closed";
    public const string BookingCancelledWithoutRefund = "telegram.booking.cancelled_without_refund";
    public const string BookingCancelledMovedLate = "telegram.booking.cancelled_moved_late";
    // #2559 — a seat freed by a cancellation is offered to the queue. The person is TOLD, because a
    // promotion nobody hears about leaves the seat empty anyway, which is the defect being fixed.
    public const string WaitlistPromoted = "telegram.waitlist.promoted";

    public const string BookingUpcomingList = "telegram.booking.upcoming_list";
    public const string BookingNoUpcoming = "telegram.booking.no_upcoming";

    // #2708 — the bot's honest «no». Both booking switches used to fall through to «confirmed» /
    // «cancelled», so an outcome they did not name TOLD THE PERSON IT WORKED. NotFound already did that:
    // ask to book a slot that does not exist, and the bot said «booking confirmed».
    public const string BookingFailed = "telegram.booking.failed";

    public const string ErrorBindingRequired = "telegram.error.binding_required";
    public const string ErrorAccountNotLinked = "telegram.error.account_not_linked";

    // #4527 — the /confirm side of studio-bot-in-groups. Mirrors #4503's StartWrongChatType, inverted:
    // an announcement channel IS a group by definition, so /confirm refuses everywhere else instead.
    public const string ConfirmWrongChatType = "telegram.command.confirm.wrong_chat_type";
    public const string ConfirmSucceeded = "telegram.command.confirm.succeeded";
    // One key for every refusal reason (bad/expired/reused code, non-admin confirmer, chat already
    // registered) — same posture as BookingFailed above: the group admin gets an honest "did not work",
    // not a raw domain error key, and Studio settings (where the code came from) is where they retry.
    public const string ConfirmFailed = "telegram.command.confirm.failed";
}
