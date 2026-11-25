// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Embed;

namespace FlowOS.Web.Booking;

// #11443 — the code → text maps of the booking forms, as data. VenuelessBookingPage.GuestErrorMessage, BookingPage.GuestErrorMessageFor and
// BookingWidgetPage.RefusalKey were `switch` expressions whose arms were rows, not decisions (complexity 77, 85 and 84 on the coverage report's
// Risk Hotspots), and the first two said the same thirteen things twice. A table is read by BookingErrorKeysTests row by row; the page asks it
// for the key of a code and then for the text of that key. The refusals that need a number or an address (the attempts left, the claim's
// recipient) stay as arms of the pages: a text with a parameter is not a row.
//
// The value is a key of PublicResource. A code the guest tables do not name falls through to the page's own default.
internal static class BookingErrorKeys
{
    internal static string? KeyFor(IReadOnlyDictionary<string, string> table, string? code) =>
        code is not null && table.TryGetValue(code, out var key) ? key : null;

    // The registration door's own refusals — what a guest is told on /events/{SlotId}/book and, with one row more, on the booking page of a space.
    internal static readonly IReadOnlyDictionary<string, string> VenuelessGuest = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["account.phone_key_invalid"] = "Booking.Guest.Error.PhoneInvalid",
        ["booking.guest_name_required"] = "Booking.Guest.Error.NameRequired",
        ["otp_code_required"] = "Booking.Guest.Error.OtpCodeRequired",
        ["auth.sms_provider_not_configured"] = "Booking.Guest.Error.OtpUnavailable",
        ["auth.phone_otp_send_failed"] = "Booking.Guest.Error.OtpSendFailed",
        ["auth.phone_otp_not_found"] = "Booking.Guest.Error.OtpNotFound",
        ["auth.phone_otp_already_used"] = "Booking.Guest.Error.OtpAlreadyUsed",
        ["auth.phone_otp_expired"] = "Booking.Guest.Error.OtpExpired",
        ["auth.phone_otp_attempts_exceeded"] = "Booking.Guest.Error.OtpAttemptsExceeded",
        ["auth.phone_otp_incorrect"] = "Booking.Guest.Error.OtpIncorrect",
        ["create_failed"] = "Booking.Guest.Error.CreateFailed",
        ["phone_held_by_another_sign_in"] = "Booking.Guest.Error.PhoneHeldElsewhere",
        ["phone_split_across_accounts"] = "Booking.Guest.Error.PhoneSplit",
        ["guest_rate_limited"] = "Booking.Guest.Error.RateLimited",
    };

    // #6215 — the booking page's guest form: the same rows and the e-mail one. It is a different form from the booking switch above it, so a
    // booking domain code never reaches this table.
    internal static readonly IReadOnlyDictionary<string, string> BookingGuest = new Dictionary<string, string>(VenuelessGuest, StringComparer.Ordinal)
    {
        ["booking.guest_email_invalid"] = "Booking.Guest.Error.EmailInvalid",
    };

    // The same domain keys BookingPage.ErrorMessageFor maps (spec → Refusals): a key added to one is added to both. Anything not named is the generic one.
    internal const string WidgetGenericRefusal = "Widget.Refusal.Generic";

    internal static readonly IReadOnlyDictionary<string, string> WidgetRefusal = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["booking.class_is_full"] = "Widget.Refusal.Full",
        ["booking.slot_not_open_for_booking"] = "Widget.Refusal.Closed",
        ["booking.class_already_started"] = "Widget.Refusal.Closed",
        ["booking.duplicate_active_booking"] = "Widget.Refusal.Duplicate",
        ["booking.instructor_cannot_book_own_class"] = "Widget.Refusal.Instructor",
        ["tenant.suspended"] = "Widget.Refusal.Studio",
        ["tenant.booking_not_open"] = "Widget.Refusal.Studio",
        [WidgetBookingClient.PhoneInvalid] = "Booking.Guest.Error.PhoneInvalid",
        [WidgetBookingClient.NameRequired] = "Booking.Guest.Error.NameRequired",
        [WidgetBookingClient.CodeRequired] = "Booking.Guest.Error.OtpCodeRequired",
        [WidgetBookingClient.RateLimited] = "Booking.Guest.Error.RateLimited",
        [WidgetBookingClient.ProofExpired] = "Widget.Refusal.ProofExpired",
        ["auth.sms_provider_not_configured"] = "Widget.Refusal.SendFailed",
        ["auth.phone_otp_send_failed"] = "Widget.Refusal.SendFailed",
        ["auth.phone_otp_not_found"] = "Booking.Guest.Error.OtpNotFound",
        ["auth.phone_otp_already_used"] = "Booking.Guest.Error.OtpAlreadyUsed",
        ["auth.phone_otp_expired"] = "Booking.Guest.Error.OtpExpired",
        ["auth.phone_otp_attempts_exceeded"] = "Booking.Guest.Error.OtpAttemptsExceeded",
        ["auth.phone_otp_incorrect"] = "Booking.Guest.Error.OtpIncorrect",
    };

    internal static string WidgetRefusalFor(string code) =>
        WidgetRefusal.TryGetValue(code, out var key) ? key : WidgetGenericRefusal;
}
