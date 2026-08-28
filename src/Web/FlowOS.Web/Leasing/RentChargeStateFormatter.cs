// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Leasing;

// Mirrors DebtStateFormatter — the feed row's title/fallback are plain text, not run through
// IStringLocalizer, matching that sibling's own precedent rather than introducing a second convention.
internal static class RentChargeStateFormatter
{
    public static string Description(RentChargeDto charge) => charge.Status switch
    {
        "Settled" => "Оренда · оплачено",
        "Waived" => "Оренда · списано",
        "Cancelled" => "Оренда · скасовано",
        _ => "Оренда приміщення",
    };

    public static string PayerFallback() => "Практик";
}
