using System.Text.Json;
using SysProcess = System.Diagnostics.Process;
using SysProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace FlowOS.Tools.GitHub.Ci;

/// <summary>
/// Fires a desktop notification and writes a local result artifact when a CI test run completes.
/// Notification chain: Windows BurntToast → Windows WinRT toast → Linux notify-send → macOS osascript → silent.
/// Result artifact: .tmp/flowos/ci-results/pr-{N}.json — readable by `flowos-github ci status --pr N`.
/// </summary>
internal static class CiNotifier
{
    public static void Notify(string repoRoot, int prNumber, int passed, int failed, int total, bool success)
    {
        WriteResultArtifact(repoRoot, prNumber, passed, failed, total, success);
        TryDesktopNotification(prNumber, passed, failed, success);
    }

    public static void NotifyPrOpened(int prNumber, string url)
        => Send($"🔗 PR #{prNumber} opened", url);

    public static void NotifyTestsStarted(int prNumber)
        => Send($"⏳ PR #{prNumber} — CI running", "Tests started in background");

    public static void NotifyLaunchFailed(int prNumber, string reason)
        => Send($"❌ PR #{prNumber} — CI launch failed", reason);

    // ── Result artifact ──────────────────────────────────────────────────────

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

    // ── Desktop notification ─────────────────────────────────────────────────

    private static void TryDesktopNotification(int prNumber, int passed, int failed, bool success)
    {
        var icon = success ? "✅" : "❌";
        var title = $"{icon} PR #{prNumber} — {(success ? "PASSED" : "FAILED")}";
        var body = $"{passed} passed · {failed} failed";
        Send(title, body);
    }

    private static void Send(string title, string body)
    {
        if (OperatingSystem.IsWindows())
        {
            if (!TryBurntToast(title, body))
                TryWinRtToast(title, body);
        }
        else if (OperatingSystem.IsLinux())
        {
            TryNotifySend(title, body);
        }
        else if (OperatingSystem.IsMacOS())
        {
            TryOsaScript(title, body);
        }
    }

    private static bool TryBurntToast(string title, string body)
    {
        // BurntToast is a widely-installed PowerShell module on Windows dev machines.
        var escaped = body.Replace("'", "''");
        var titleEscaped = title.Replace("'", "''");
        var script = $"New-BurntToastNotification -Text '{titleEscaped}', '{escaped}'";
        return RunSilent("powershell", $"-NoProfile -NonInteractive -Command \"{script}\"", timeoutMs: 8000);
    }

    private static void TryWinRtToast(string title, string body)
    {
        // Windows.UI.Notifications WinRT API — available on Windows 10/11 without extra packages.
        // Use the PowerShell AUMID which is already registered in Windows; an arbitrary app name
        // ('FlowOS CI') is not registered and CreateToastNotifier silently drops the toast.
        var script = """
            $app = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
            $xml = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent(
                [Windows.UI.Notifications.ToastTemplateType]::ToastText02)
            $xml.GetElementsByTagName('text')[0].AppendChild($xml.CreateTextNode($args[0])) | Out-Null
            $xml.GetElementsByTagName('text')[1].AppendChild($xml.CreateTextNode($args[1])) | Out-Null
            $toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
            [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($app).Show($toast)
            """;
        RunSilent("powershell",
            $"-NoProfile -NonInteractive -Command \"& {{ {script} }}\" -- \"{title}\" \"{body}\"",
            timeoutMs: 8000);
    }

    private static void TryNotifySend(string title, string body)
    {
        RunSilent("notify-send", $"\"{title}\" \"{body}\"", timeoutMs: 5000);
    }

    private static void TryOsaScript(string title, string body)
    {
        var script = $"display notification \"{body}\" with title \"{title}\"";
        RunSilent("osascript", $"-e '{script}'", timeoutMs: 5000);
    }

    private static bool RunSilent(string exe, string args, int timeoutMs)
    {
        try
        {
            var psi = new SysProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var proc = SysProcess.Start(psi);
            if (proc is null) return false;
            var exited = proc.WaitForExit(timeoutMs);
            return exited && proc.ExitCode == 0;
        }
        catch { return false; }
    }
}

internal sealed record CiResultRecord(
    int PrNumber,
    DateTimeOffset CompletedAt,
    bool Success,
    int Total,
    int Passed,
    int Failed);
