// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Payments;

// #7354 (D15-S2, S4; board Payments) — what the head of the space tab «Оплати» and the day headers of its history add up. Money that was kept is a payment the studio
// took (Completed, Accepted); money that went back, or is owed back, is struck through on its row and counts in no sum.
public static class PaymentsWeek
{
    public const string MarkCard = "К";
    public const string MarkOnSite = "М";
    public const string MarkReturned = "↩";

    public sealed record Summary(long TotalKopecks, IReadOnlyList<long> DayKopecks, int TodayIndex);

    public static bool IsReceived(PaymentDto p) => p.Status is "Completed" or "Accepted";

    public static bool IsReturned(PaymentDto p) => p.Status is "Refunded" or "RefundOwed";

    // К — taken through a rail (card), М — taken on the spot by the host, ↩ — goes back. A pending or failed payment has taken no money by any means, so it carries none.
    public static string? MarkOf(PaymentDto p) => p switch
    {
        _ when IsReturned(p) => MarkReturned,
        _ when !IsReceived(p) => null,
        { Provider: not null } => MarkCard,
        { AcceptedMethod: not null } => MarkOnSite,
        _ => null,
    };

    public static string? MarkLabelOf(PaymentDto p) => MarkOf(p) switch
    {
        MarkCard => AdminText.Get("Payments.Mark.Card"),
        MarkOnSite => AdminText.Get("Payments.Mark.OnSite"),
        MarkReturned => AdminText.Get("Payments.Mark.Returned"),
        _ => null,
    };

    // The Monday-to-Sunday week that holds "now" in the studio's own clock; seven sums, today's index, and their total.
    public static Summary Of(IEnumerable<PaymentDto> payments, DateTimeOffset nowUtc, Func<DateTimeOffset, DateTimeOffset> toStudio)
    {
        var today = toStudio(nowUtc).Date;
        var todayIndex = DayIndex(today);
        var monday = today.AddDays(-todayIndex);
        var days = new long[7];
        foreach (var payment in payments.Where(IsReceived))
        {
            var offset = (toStudio(payment.CreatedAt).Date - monday).Days;
            if (offset is >= 0 and < 7)
                days[offset] += payment.AmountKopecks;
        }

        return new Summary(days.Sum(), days, todayIndex);
    }

    // The sum under a day header: the received payments of the day that the row at <paramref name="firstOfDay"/> opens.
    public static long DaySum(IReadOnlyList<PaymentDto?> rowsInOrder, int firstOfDay, Func<DateTimeOffset, DateTimeOffset> toStudio)
    {
        var day = toStudio(rowsInOrder[firstOfDay]?.CreatedAt ?? default).Date;
        long sum = 0;
        for (var i = firstOfDay; i < rowsInOrder.Count; i++)
        {
            if (rowsInOrder[i] is not { } payment)
                continue;
            if (toStudio(payment.CreatedAt).Date != day)
                break;
            if (IsReceived(payment))
                sum += payment.AmountKopecks;
        }

        return sum;
    }

    private static int DayIndex(DateTime date) => ((int)date.DayOfWeek + 6) % 7;
}
