// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Quotas;

// One payee's online payments this month against its limit (DEC-433). `Limit` null is a payee with no limit (Pro); then nothing was counted and
// `Used` is 0. `MonthEnds` is the first instant of the next local month — the moment the count starts again; `ResetsOn` is that day in the
// owner's zone, the date the host is told («до 1 січня»).
public readonly record struct OnlinePaymentQuotaReading(int? Limit, int Used, DateTimeOffset MonthEnds, DateOnly ResetsOn = default)
{
    public bool IsReached => Limit is { } max && Used >= max;

    // The one warning the host sees (DEC-433 item 4): from 80 % of the limit, before it is reached.
    public bool IsNear => Limit is { } max && !IsReached && Used * 5 >= max * 4;
}
