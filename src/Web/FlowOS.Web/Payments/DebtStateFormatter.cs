// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;

namespace FlowOS.Web.Payments;

// #3478 — the word a debt row reads by, kept beside PaymentStatusFormatter because the two share a
// place in the row (the state eyebrow) and must not drift into different vocabularies.
//
// «Не оплачено» (and «Оплачено частково» for a part-paid balance — #5892: «Не оплачено · частково»
// contradicted itself), never «Прострочено» or «Борг»: the studio is being told a balance is unsettled, which
// is a fact. «Прострочено» would assert a due date nothing in the model holds, and «Борг» reads as an
// accusation about the person rather than a state of the order — the same care #3417 took over
// «Не завершено» for an abandoned checkout.
internal static class DebtStateFormatter
{
    public static string Localize(bool partiallySettled) =>
        AdminText.Get(partiallySettled ? "State.Debt.PartiallyPaid" : "State.Debt.Unpaid");
}
