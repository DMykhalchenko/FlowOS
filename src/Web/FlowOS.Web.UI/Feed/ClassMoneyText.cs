// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// The two money lines of a host's class row (#8142, D14-H8): «2 не оплатили · 700 ₴» and «Поверніть 3 оплати · 1 050 ₴». The counts and sums are the
// client's (ClassMoneyClient); the words and the plural are here, apart from the page, so a test can state them.
internal static class ClassMoneyText
{
    // Whole hryvnias when whole, kopecks only when not, groups of three set apart by a no-break space — «1 050», as the board draws it.
    public static string Sum(long kopecks, CultureInfo culture)
    {
        var format = (NumberFormatInfo)culture.NumberFormat.Clone();
        format.NumberGroupSeparator = "\u00A0";
        return (kopecks / 100m).ToString(kopecks % 100 == 0 ? "#,##0" : "#,##0.00", format);
    }

    public static string? Unpaid(ClassMoney money, IStringLocalizer<PublicResource> localizer, CultureInfo culture) =>
        money.UnpaidCount <= 0
            ? null
            : string.Format(culture, localizer["ClassRow.AlertUnpaid"].Value, money.UnpaidCount, Sum(money.UnpaidKopecks, culture));

    // #8150, board Statuses: the student's own line «Оплатіть до 09:00 · 350 ₴». Without a deadline (an optional policy, an order older than the field) it is «Оплатіть · 350 ₴»; a deadline on
    // another studio day names the day too — a text the board does not draw (on the registry list).
    public static string PayBy(long kopecks, DateTimeOffset? payByUtc, FlowOS.Web.Scheduling.StudioTime studio, IStringLocalizer<PublicResource> localizer, CultureInfo culture)
    {
        var sum = Sum(kopecks, culture);
        if (payByUtc is not { } due)
            return string.Format(culture, localizer["ClassRow.AlertPay"].Value, sum);

        var local = studio.ToDisplay(due);
        var when = local.Date == studio.Today
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("d MMM, HH:mm", culture);
        return string.Format(culture, localizer["ClassRow.AlertPayBy"].Value, when, sum);
    }

    public static string? Refund(ClassMoney money, IStringLocalizer<PublicResource> localizer, CultureInfo culture) =>
        money.RefundCount <= 0
            ? null
            : string.Format(culture, localizer[Plural(money.RefundCount, "ClassRow.AlertRefund")].Value, money.RefundCount, Sum(money.RefundKopecks, culture));

    // The refund line has three Ukrainian forms (1, 21 · 2–4, 22–24 · the rest, 11–14 included); the resource names them One / Few / Many, and English carries the same three keys with the same text. The unpaid line has ONE form for every count («Без оплати: N …», A-1, owner 2026-10-21): the verb of «не оплатили» had a gender, the noun phrase has none.
    internal static string Plural(int count, string key)
    {
        var tens = count % 100;
        var units = count % 10;
        return key + (units == 1 && tens != 11 ? "One" : units is >= 2 and <= 4 && tens is < 12 or > 14 ? "Few" : "Many");
    }
}
