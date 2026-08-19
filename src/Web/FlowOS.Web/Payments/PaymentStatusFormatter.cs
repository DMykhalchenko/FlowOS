// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

// PaymentFeedItem's StudioName slot carries the payment status (#2440) — the raw enum-serialized
// string (PaymentDto.Status, from PaymentStatus.ToString()) must not leak to the UI unlocalized.
internal static class PaymentStatusFormatter
{
    public static string Localize(string status) => status switch
    {
        "Pending" => "Очікує",
        "Completed" => "Оплачено",
        "Failed" => "Не вдалося",
        "Refunded" => "Повернено",
        "Accepted" => "Прийнято",
        "RefundOwed" => "Потрібно повернути",
        // #3417 — «Не завершено», not «Прострочено»: the host is being told the checkout was abandoned,
        // which is a fact about the attempt. «Прострочено» would read as a debt that fell overdue, and
        // there is no debt — no money moved.
        "Expired" => "Не завершено",
        _ => status,
    };
}
