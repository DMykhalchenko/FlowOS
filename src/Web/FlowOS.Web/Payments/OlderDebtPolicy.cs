// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

/// <summary>
/// #9386 — a debt older than a month is not hidden from «Потребує дії» but folded into one row «Старіші за місяць · N» (owner 2026-11-03, boards PaymentsOlder / PaymentsOlderOpen).
/// The age is counted from the debt's own date (<c>HostDebtView.CreatedAt</c>): the order is the only moment the row carries.
/// </summary>
public static class OlderDebtPolicy
{
    public static readonly TimeSpan Threshold = TimeSpan.FromDays(30);

    private const int WeeksUpToDays = 56;

    public static bool IsOlder(DebtFeedItem debt, DateTimeOffset now) => now - debt.Debt.CreatedAt > Threshold;

    /// <summary>The board's age: whole weeks while it is under two months («5 тиж.»), whole months after («2 міс.»).</summary>
    public static (AgeUnit Unit, int Count) Age(DebtFeedItem debt, DateTimeOffset now)
    {
        var days = Math.Max(0, (int)(now - debt.Debt.CreatedAt).TotalDays);
        return days < WeeksUpToDays ? (AgeUnit.Weeks, Math.Max(1, days / 7)) : (AgeUnit.Months, days / 30);
    }
}

public enum AgeUnit { Weeks, Months }
