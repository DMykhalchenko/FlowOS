using System.Globalization;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>The label of a release window — the ISO week the run belongs to («2026-W46»). Production is promoted weekly (docs/process/project-management/release-windows.md), so a window is a week.</summary>
public static class HelpCaptureWindow
{
    public static string Label(DateOnly date)
    {
        var week = ISOWeek.GetWeekOfYear(date.ToDateTime(TimeOnly.MinValue));
        var year = ISOWeek.GetYear(date.ToDateTime(TimeOnly.MinValue));
        return string.Create(CultureInfo.InvariantCulture, $"{year}-W{week:00}");
    }
}
