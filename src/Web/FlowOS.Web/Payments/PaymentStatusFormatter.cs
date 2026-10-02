// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Payments;

// PaymentFeedItem's StudioName slot carries the payment status (#2440) — the raw enum-serialized
// string (PaymentDto.Status, from PaymentStatus.ToString()) must not leak to the UI unlocalized.
internal static class PaymentStatusFormatter
{
    public static string Localize(string status) => LocalizeOrNull(status) ?? status;

    // #6846 — the ink of the status mark on the row. Positive = settled in money; Warning = the operator has
    // something to do or it went wrong; Neutral = in flight or already returned.
    public static FeedStatusTone Tone(string status) => status switch
    {
        "Completed" or "Accepted" => FeedStatusTone.Positive,
        "Failed" or "Expired" or "RefundOwed" => FeedStatusTone.Warning,
        _ => FeedStatusTone.Neutral,
    };

    // null for a status with no word, so a sheet can show no badge instead of the enum name in a pill.
    public static string? LocalizeOrNull(string status) => status switch
    {
        "Pending" => AdminText.Get("State.Payment.Pending"),
        "Completed" => AdminText.Get("State.Payment.Completed"),
        "Failed" => AdminText.Get("State.Payment.Failed"),
        "Refunded" => AdminText.Get("State.Payment.Refunded"),
        "Accepted" => AdminText.Get("State.Payment.Accepted"),
        "RefundOwed" => AdminText.Get("State.Payment.RefundOwed"),
        // #3417 — «Не завершено», not «Прострочено»: the host is being told the checkout was abandoned,
        // which is a fact about the attempt. «Прострочено» would read as a debt that fell overdue, and
        // there is no debt — no money moved.
        "Expired" => AdminText.Get("State.Payment.Expired"),
        _ => null,
    };
}
