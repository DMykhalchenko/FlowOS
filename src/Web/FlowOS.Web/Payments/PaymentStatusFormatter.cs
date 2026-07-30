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
        _ => status,
    };
}
