// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

/// <summary>
/// #9386 — a debt older than a month is not hidden from «Потребує дії» but folded into one row «Старіші за місяць · N» (owner 2026-11-03, boards PaymentsOlder / PaymentsOlderOpen).
/// The age is counted from the end of the class the debt is for (<c>HostDebtView.ClassEndUtc</c>); a debt with no class behind it (not a booking's, or its slot is gone)
/// falls back to the order's own date.
/// </summary>
public static class OlderDebtPolicy
{
    public static readonly TimeSpan Threshold = TimeSpan.FromDays(30);

    private const int WeeksUpToDays = 56;

    private static DateTimeOffset Since(DebtFeedItem debt) => debt.Debt.ClassEndUtc ?? debt.Debt.CreatedAt;

    public static bool IsOlder(DebtFeedItem debt, DateTimeOffset now) => now - Since(debt) > Threshold;

    /// <summary>The board's age: whole weeks while it is under two months («5 тиж.»), whole months after («2 міс.»).</summary>
    public static (AgeUnit Unit, int Count) Age(DebtFeedItem debt, DateTimeOffset now)
    {
        var days = Math.Max(0, (int)(now - Since(debt)).TotalDays);
        return days < WeeksUpToDays ? (AgeUnit.Weeks, Math.Max(1, days / 7)) : (AgeUnit.Months, days / 30);
    }
}

public enum AgeUnit { Weeks, Months }
