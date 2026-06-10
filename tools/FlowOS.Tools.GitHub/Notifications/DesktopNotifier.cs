using SysProcess = System.Diagnostics.Process;
using SysProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace FlowOS.Tools.GitHub.Notifications;

/// <summary>
/// Fires OS desktop notifications, best-effort and never throwing. Notification chain:
/// Windows BurntToast → Windows WinRT toast → Linux notify-send → macOS osascript → silent.
/// Suppressed when <c>FLOWOS_NO_DESKTOP_NOTIFY</c> is truthy (for CI/headless/quiet runs).
/// This is the shared sender; event-specific wording lives in <see cref="NotificationMessages"/>.
/// </summary>
internal static class DesktopNotifier
{
    public const string OptOutEnvVar = "FLOWOS_NO_DESKTOP_NOTIFY";

    public static void Send(DesktopNotification notification)
    {
        if (IsSuppressed(Environment.GetEnvironmentVariable))
            return;

        Send(notification.Title, notification.Body, notification.Urgency);
    }

    /// <summary>Pure suppression decision (testable): true when the opt-out env var is truthy.</summary>
    public static bool IsSuppressed(Func<string, string?> getEnv)
    {
        var value = getEnv(OptOutEnvVar);
        return value is not null
            && (value is "1"
                || value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    private static void Send(string title, string body, NotificationUrgency urgency)
    {
        if (OperatingSystem.IsWindows())
        {
            if (!TryBurntToast(title, body))
                TryWinRtToast(title, body);
        }
        else if (OperatingSystem.IsLinux())
        {
            TryNotifySend(title, body, urgency);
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

    private static void TryNotifySend(string title, string body, NotificationUrgency urgency)
    {
        var level = urgency == NotificationUrgency.Critical ? "critical" : "normal";
        RunSilent("notify-send", $"--app-name=FlowOS --urgency={level} \"{title}\" \"{body}\"", timeoutMs: 5000);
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
