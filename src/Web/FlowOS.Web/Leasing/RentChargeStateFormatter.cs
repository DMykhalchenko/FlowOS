// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;

namespace FlowOS.Web.Leasing;

// Mirrors DebtStateFormatter: resolved through AdminText (#5892) because the feed row is a record with no
// DI. «Waived» reads «не стягується», never «списано»: to the practitioner who pays, «списано» means charged.
internal static class RentChargeStateFormatter
{
    public static string Description(RentChargeDto charge) => charge.Status switch
    {
        "Settled" => AdminText.Get("State.RentCharge.Settled"),
        "Waived" => AdminText.Get("State.RentCharge.Waived"),
        "Cancelled" => AdminText.Get("State.RentCharge.Cancelled"),
        _ => AdminText.Get("State.RentCharge.Default"),
    };

    public static string PayerFallback() => AdminText.Get("State.PractitionerFallback");
}
