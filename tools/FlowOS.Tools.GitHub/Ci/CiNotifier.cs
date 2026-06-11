using System.Text.Json;
using FlowOS.Tools.GitHub.Ci.Models;
using FlowOS.Tools.GitHub.Notifications;

namespace FlowOS.Tools.GitHub.Ci;

/// <summary>
/// CI-specific notifications: fires a desktop notification (via the shared <see cref="DesktopNotifier"/>)
/// and writes a local result artifact when a CI test run completes.
/// Result artifact: .tmp/flowos/ci-results/pr-{N}.json — readable by `flowos-github ci status --pr N`.
/// </summary>
internal static class CiNotifier
{
    public static void Notify(
        string repoRoot, int prNumber, int passed, int failed, int skipped, int total, bool success,
        int analyzerWarnings, bool formatClean, CiTestBreakdown breakdown)
    {
        WriteResultArtifact(repoRoot, prNumber, passed, failed, total, success);
        DesktopNotifier.Send(NotificationMessages.CiResult(
            prNumber, passed, failed, skipped, success, analyzerWarnings, formatClean, breakdown));
    }

    public static void NotifyPrOpened(int prNumber, string url)
        => DesktopNotifier.Send(NotificationMessages.PrOpened(prNumber, url));

    public static void NotifyTestsStarted(int prNumber)
        => DesktopNotifier.Send(NotificationMessages.CiStarted(prNumber));

    public static void NotifyLaunchFailed(int prNumber, string reason)
        => DesktopNotifier.Send(NotificationMessages.CiLaunchFailed(prNumber, reason));

    private static void WriteResultArtifact(string repoRoot, int prNumber, int passed, int failed, int total, bool success)
    {
        try
        {
            var dir = Path.Combine(repoRoot, ".tmp", "flowos", "ci-results");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"pr-{prNumber}.json");
            var record = new CiResultRecord(
                PrNumber: prNumber,
                CompletedAt: DateTimeOffset.UtcNow,
                Success: success,
                Total: total,
                Passed: passed,
                Failed: failed);
            File.WriteAllText(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

internal sealed record CiResultRecord(
    int PrNumber,
    DateTimeOffset CompletedAt,
    bool Success,
    int Total,
    int Passed,
    int Failed);
