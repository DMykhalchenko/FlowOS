// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Payments;

// #6317 — PaymentDetail's record rows read two stored CODES (AcceptedMethod, RefundReason) and one enum
// name (Provider). None may reach the UI raw, so an unrecognised value yields null and the row is omitted:
// a free-text support reason printed verbatim would be a technical value on an operator surface.
internal static class PaymentRecordFormatter
{
    // The host's recorded choice wins; a payment settled without a host (online, POS terminal) has no
    // AcceptedMethod and is described by the rail that took the money instead.
    public static string? Method(string? acceptedMethod, string? provider) => acceptedMethod switch
    {
        "cash" => AdminText.Get("Payments.MethodCash"),
        "pos" => AdminText.Get("Payments.MethodPos"),
        "online" => AdminText.Get("Payments.MethodOnline"),
        "comp" => AdminText.Get("Payments.MethodComp"),
        null => provider switch
        {
            nameof(PaymentProvider.Monobank) => AdminText.Get("Payments.MethodMonobank"),
            nameof(PaymentProvider.LiqPay) => AdminText.Get("Payments.MethodLiqPay"),
            nameof(PaymentProvider.PrivatBankTerminal) => AdminText.Get("Payments.MethodPrivatBankTerminal"),
            nameof(PaymentProvider.MonobankTerminal) => AdminText.Get("Payments.MethodMonobankTerminal"),
            _ => null,
        },
        _ => null,
    };

    // The RefundOwedReason codes plus the two a host-initiated settle writes (PaymentDetail's
    // "host_settled", CreditDetail's "returned_by_host").
    public static string? RefundReason(string? reason) => reason switch
    {
        RefundOwedReason.BookingCancelled => AdminText.Get("Payments.RefundReason.BookingCancelled"),
        RefundOwedReason.ShopOrderCancelled => AdminText.Get("Payments.RefundReason.ShopOrderCancelled"),
        RefundOwedReason.SettledAfterOrderVoided => AdminText.Get("Payments.RefundReason.OrderVoided"),
        RefundOwedReason.LateSettlementAfterFailure => AdminText.Get("Payments.RefundReason.LateSettlement"),
        RefundOwedReason.ReversedByProvider => AdminText.Get("Payments.RefundReason.ReversedByProvider"),
        RefundOwedReason.AmountMismatch => AdminText.Get("Payments.RefundReason.AmountMismatch"),
        RefundOwedReason.SettledAfterPurchaseCancelled => AdminText.Get("Payments.RefundReason.PurchaseCancelled"),
        RefundOwedReason.MergeDuplicate => AdminText.Get("Payments.RefundReason.MergeDuplicate"),
        RefundOwedReason.GiftNotActivated => AdminText.Get("Payments.RefundReason.GiftNotActivated"),
        RefundOwedReason.TransferDifference => AdminText.Get("Payments.RefundReason.TransferDifference"),
        RefundOwedReason.PaidTwice => AdminText.Get("Payments.RefundReason.PaidTwice"),
        "host_settled" or "returned_by_host" => AdminText.Get("Payments.RefundReason.HostSettled"),
        _ => null,
    };
}
