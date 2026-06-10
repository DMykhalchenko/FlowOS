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
}
