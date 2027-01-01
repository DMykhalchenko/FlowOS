// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Web.Shop;

// #13749 — the refusals of a guest order whose words need no number of their own (a PublicResource key per code). What is left, what it costs
// now and the attempts left carry a value, so the sheet words those itself. Not BookingErrorKeys: its rows offer another way to BOOK.
internal static class ShopOrderRefusals
{
    internal const string NameRequired = "booking.guest_name_required";
    internal const string PhoneInvalid = "account.phone_key_invalid";
    internal const string CodeRequired = "otp_code_required";
    internal const string ResendTooSoon = "auth.phone_otp_resend_too_soon";
    /// <summary>The order was sent and its outcome is not known.</summary>
    internal const string Unexpected = "guest_unexpected_error";
    internal const string GenericKey = "ShopOrder.Error.Generic";

    internal static readonly IReadOnlyDictionary<string, string> Rows = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [NameRequired] = "Booking.Guest.Error.NameRequired",
        [PhoneInvalid] = "Booking.Guest.Error.PhoneInvalid",
        [CodeRequired] = "Booking.Guest.Error.OtpCodeRequired",
        ["guest_rate_limited"] = "Booking.Guest.Error.RateLimited",
        ["auth.sms_provider_not_configured"] = "ShopOrder.Error.CodeNotSent",
        ["auth.phone_otp_send_failed"] = "ShopOrder.Error.CodeNotSent",
        ["auth.phone_otp_not_found"] = "Booking.Guest.Error.OtpNotFound",
        ["auth.phone_otp_already_used"] = "Booking.Guest.Error.OtpAlreadyUsed",
        ["auth.phone_otp_expired"] = "Booking.Guest.Error.OtpExpired",
        ["auth.phone_otp_attempts_exceeded"] = "Booking.Guest.Error.OtpAttemptsExceeded",
        ["auth.phone_otp_incorrect"] = "Booking.Guest.Error.OtpIncorrect",
        [DomainErrorCodes.Shop.ProductUnavailable] = "ShopOrder.Error.Unavailable",
    };

    internal static string KeyFor(string code) => Rows.GetValueOrDefault(code, GenericKey);

    /// <summary>What is wrong with the code itself: said under the code, not beside the product.</summary>
    internal static bool IsAboutTheCode(string code) =>
        code == CodeRequired || (code.StartsWith("auth.phone_otp_", StringComparison.Ordinal) && code != "auth.phone_otp_send_failed");
}
