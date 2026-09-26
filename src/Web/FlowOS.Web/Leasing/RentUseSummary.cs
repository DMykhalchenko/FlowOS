// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Web.Leasing;

// #6315 — the lease sheet's «use» block. A Cancelled charge is excluded from every figure: its
// occurrence never happened, so nothing was used and nothing was owed (DEC-096).
public sealed record RentUseSummary(int Classes, long BilledKopecks, long SettledKopecks, long DueKopecks, long WaivedKopecks)
{
    public static RentUseSummary Of(IEnumerable<(RentChargeStatus Status, long AmountKopecks)> charges)
    {
        var used = charges.Where(c => c.Status != RentChargeStatus.Cancelled).ToList();
        return new RentUseSummary(
            used.Count,
            used.Sum(c => c.AmountKopecks),
            used.Where(c => c.Status == RentChargeStatus.Settled).Sum(c => c.AmountKopecks),
            used.Where(c => c.Status == RentChargeStatus.Due).Sum(c => c.AmountKopecks),
            used.Where(c => c.Status == RentChargeStatus.Waived).Sum(c => c.AmountKopecks));
    }
}
