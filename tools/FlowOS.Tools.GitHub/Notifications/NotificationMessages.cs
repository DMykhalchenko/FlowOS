using FlowOS.Tools.GitHub.Health.Models;

namespace FlowOS.Tools.GitHub.Notifications;

/// <summary>
/// Pure composers turning an event into a <see cref="DesktopNotification"/>. Kept separate from the
/// sender so the wording and urgency are unit-testable without shelling out. Tone: one glanceable
/// line, failures marked critical.
/// </summary>
internal static class NotificationMessages
{
    public static DesktopNotification CiResult(int prNumber, int passed, int failed, bool success)
        => new(
            $"{(success ? "✅" : "❌")} PR #{prNumber} — CI {(success ? "PASSED" : "FAILED")}",
            $"{passed} passed · {failed} failed",
            success ? NotificationUrgency.Normal : NotificationUrgency.Critical);

    public static DesktopNotification PrOpened(int prNumber, string url)
        => new($"🔗 PR #{prNumber} opened", url);

    public static DesktopNotification CiStarted(int prNumber)
        => new($"⏳ PR #{prNumber} — CI running", "Tests started in background");

    public static DesktopNotification CiLaunchFailed(int prNumber, string reason)
        => new($"❌ PR #{prNumber} — CI launch failed", reason, NotificationUrgency.Critical);

    public static DesktopNotification DeployResult(string environment, string version, bool success, string detail)
        => new(
            $"{(success ? "🚀" : "❌")} Deploy {(success ? "✓" : "✗")} {environment}",
            success ? $"{version} — {detail}" : detail,
            success ? NotificationUrgency.Normal : NotificationUrgency.Critical);

    /// <summary>
    /// One consolidated, glanceable notification for a daemon poll tick — counts in the title, a few
    /// concrete items in the body. Returns null when nothing noteworthy happened (so the daemon stays
    /// quiet rather than firing an empty notification).
    /// </summary>
    public static DesktopNotification? RepoActivity(
        IReadOnlyList<(int Number, string Title)> opened,
        IReadOnlyList<(int Number, string Title)> closed,
        IReadOnlyList<int> mergedPrs)
    {
        var summary = new List<string>();
        if (closed.Count > 0) summary.Add($"✓ {closed.Count} closed");
        if (opened.Count > 0) summary.Add($"○ {opened.Count} opened");
        if (mergedPrs.Count > 0) summary.Add($"⛙ {mergedPrs.Count} PR merged");
        if (summary.Count == 0)
            return null;

        var lines = new List<string>();
        lines.AddRange(closed.Take(3).Select(i => $"✓ #{i.Number} {Short(i.Title)}"));
        lines.AddRange(opened.Take(3).Select(i => $"○ #{i.Number} {Short(i.Title)}"));
        if (mergedPrs.Count > 0)
            lines.Add($"⛙ PR {string.Join(", ", mergedPrs.Take(6).Select(p => $"#{p}"))}");

        return new($"FlowOS — {string.Join(" · ", summary)}", string.Join("\n", lines));
    }

    /// <summary>
    /// Twice-daily project-health headline — verdict in the title, the blocking-gap counts and a few
    /// concrete blockers in the body. Critical urgency when there are critical findings so it cuts
    /// through; otherwise normal. Glanceable: the operator sees whether the backlog is healthy without
    /// opening the report file.
    /// </summary>
    public static DesktopNotification HealthSummary(ProjectHealthReport report)
    {
        var s = report.Summary;
        var (emoji, urgency) = s.Verdict switch
        {
            HealthVerdict.Critical => ("🔴", NotificationUrgency.Critical),
            HealthVerdict.NeedsAttention => ("🟡", NotificationUrgency.Normal),
            _ => ("🟢", NotificationUrgency.Normal),
        };

        var counts = new List<string>
        {
            $"{s.TotalOpenIssues} open",
            $"{s.CriticalCount} blocking",
            $"{s.WarningCount} warnings",
        };

        var lines = new List<string> { string.Join(" · ", counts) };
        var blockers = report.MissingParentRelations
            .Concat(report.BlockedIssues)
            .Concat(report.IssuesInClosedMilestones)
            .Take(3)
            .Select(f => f.IssueNumber is int n ? $"⚠ #{n} {Short(f.Detail)}" : $"⚠ {Short(f.Detail)}");
        lines.AddRange(blockers);

        return new($"{emoji} FlowOS health — {s.Verdict}", string.Join("\n", lines), urgency);
    }

    private static string Short(string title)
        => title.Length <= 48 ? title : title[..48].TrimEnd() + "…";
}
