// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Payments;

// «Повернення не підтверджено» is drawn twice: its own sheet and the payment's detail (#12414). What both say about the provider and the attempt is decided here.
internal static class UnconfirmedRefundText
{
    // The front page of the provider's cabinet: a payment carries no address of its own there (the data gap named on the board PR), so the link opens the cabinet and the host finds the payment by its reference.
    // #11291 — the provider is the attempt's own; the monobank address is the public site, a data gap to confirm with the owner.
    private const string LiqPayCabinetUrl = "https://www.liqpay.ua/";
    private const string MonobankCabinetUrl = "https://www.monobank.ua/";

    // A Tap to Phone refund is monobank's too (#12401, board RefundUnconfirmedTerminal).
    public static bool IsMonobank(string? provider) => IsTerminal(provider) || IsRail(provider, PaymentProvider.Monobank);

    public static string? MethodName(IStringLocalizer<AdminResource> localizer, string? acceptedMethod, string? paymentProvider, string? attemptProvider) =>
        IsTerminal(attemptProvider ?? paymentProvider)
            ? localizer["Payments.RefundSheet.TerminalWay"].Value
            : PaymentRecordFormatter.Method(acceptedMethod, paymentProvider);

    public static string CabinetUrl(string? provider) => IsMonobank(provider) ? MonobankCabinetUrl : LiqPayCabinetUrl;

    // «вчора, 12:05»: the day word for today and yesterday, the date for anything older.
    public static string AttemptMade(IStringLocalizer<AdminResource> localizer, StudioTime studioTime, DateTimeOffset createdAt)
    {
        var local = studioTime.ToDisplay(createdAt);
        var time = local.ToString("HH:mm", CultureInfo.CurrentCulture);
        var today = studioTime.Today;
        if (local.Date == today)
            return string.Format(CultureInfo.CurrentCulture, localizer["Payments.UnconfirmedRefund.AttemptToday"].Value, time);
        if (local.Date == today.AddDays(-1))
            return string.Format(CultureInfo.CurrentCulture, localizer["Payments.UnconfirmedRefund.AttemptYesterday"].Value, time);
        return local.ToString("d MMMM, HH:mm", CultureInfo.CurrentCulture);
    }

    public static bool IsTerminal(string? provider) => IsRail(provider, PaymentProvider.MonobankTerminal);

    private static bool IsRail(string? provider, PaymentProvider rail) => string.Equals(provider, rail.ToString(), StringComparison.Ordinal);
}
