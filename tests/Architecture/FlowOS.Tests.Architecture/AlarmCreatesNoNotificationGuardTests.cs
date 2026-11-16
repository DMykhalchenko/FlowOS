// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture;

// DEC-266 / D22-A1 (#7458) — «Тривогу FlowOS не объявляет»: a class entering or leaving an alarm shows a quiet banner and
// creates NO notification of any channel. The alarm events are consumed by exactly the readers that hold or release the
// occurrence; this guard fails the build the day a reader of ClassAlarmEntered / ClassAlarmEnded (or the Notifications module
// itself) starts requesting one, so «no push, no sound» is held by a test and not by a sentence.
public sealed class AlarmCreatesNoNotificationGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string[] AlarmEvents = ["ClassAlarmEntered", "ClassAlarmEnded"];

    private static readonly string[] NotificationMarkers =
        ["RequestNotificationCommand", "RequestNotificationHandler", "NotificationChannel", "Modules.Notifications"];

    [Fact]
    public void NoReaderOfAnAlarmEventRequestsANotification()
    {
        var offenders = SourceFiles("src")
            .Where(f => !f.Contains("/Scheduling.Domain/", StringComparison.Ordinal) && !f.Contains("FlowOS.Modules.Scheduling.Domain", StringComparison.Ordinal))
            .Where(f => !f.EndsWith("/Program.cs", StringComparison.Ordinal)) // the composition root names everything; the readers are the handlers it registers
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .Where(f => AlarmEvents.Any(e => f.Text.Contains(e, StringComparison.Ordinal)))
            .Where(f => NotificationMarkers.Any(m => f.Text.Contains(m, StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(RepoRoot, f.File))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A reader of a class alarm event requests a notification — an alarm is a quiet banner, never a push (DEC-266):\n  "
            + string.Join("\n  ", offenders));
    }

    [Fact]
    public void TheGuardSeesTheAlarmReaders()
    {
        var readers = SourceFiles("src")
            .Where(f => AlarmEvents.Any(e => File.ReadAllText(f).Contains(e, StringComparison.Ordinal)))
            .ToList();

        Assert.Contains(readers, f => f.EndsWith("HoldOccurrenceOnClassAlarmHandlers.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void TheNotificationsModuleDoesNotNameAnAlarmEvent()
    {
        var offenders = SourceFiles("src/Modules/Notifications")
            .Where(f => AlarmEvents.Any(e => File.ReadAllText(f).Contains(e, StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        Assert.True(offenders.Count == 0, "The Notifications module names a class alarm event:\n  " + string.Join("\n  ", offenders));
    }

    private static IEnumerable<string> SourceFiles(string relativeRoot) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, relativeRoot), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal)
                && !f.Contains("/Migrations/", StringComparison.Ordinal));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
