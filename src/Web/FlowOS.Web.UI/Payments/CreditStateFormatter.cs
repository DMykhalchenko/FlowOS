// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;

namespace FlowOS.Web.Payments;

// #4904 — the word a credit row reads by, kept beside DebtStateFormatter/PaymentStatusFormatter for
// the same reason: the row's state eyebrow must not drift into a different vocabulary.
//
// «Переплата», never «Кредит» or «Борг студії»: the studio collected more than the order required,
// which is a fact about the order, not a financial-product term («Кредит») or an accusation aimed at
// the studio («Борг студії» reads like the studio owing on some undefined obligation).
internal static class CreditStateFormatter
{
    public static string Localize() => AdminText.Get("State.Credit.Overpayment");
}
