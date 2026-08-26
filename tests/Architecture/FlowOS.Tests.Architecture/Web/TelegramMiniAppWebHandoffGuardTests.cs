namespace FlowOS.Tests.Architecture.Web;

// #4500 — the notLinked screen's entire purpose is to reach the Telegram connect action, which lives
// on the notifications settings tab. It used to hand off to the site root instead, leaving every
// visitor to find a four-level menu path by hand on a phone. Source-level assertion so a regression is
// caught without a browser — this vanilla-JS bundle has no other test harness (live verification is the
// human step, per the same reasoning as GtmTagLayerGuardTests).
public sealed class TelegramMiniAppWebHandoffGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void NotLinkedHandoff_TargetsNotificationsSettings_NotTheSiteRoot()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/telegram-miniapp/app.js");

        // The dedicated target — /me/settings, not /practitioner/settings or /admin/settings, because
        // it is the one settings route with no role policy and resolves before we know which role this
        // not-yet-linked person will turn out to be.
        Assert.Contains("'/me/settings?active=notifications'", js);

        // The notLinked branch must actually pass it, not fall through to the default WEB_URL (the
        // exact regression this guard exists to catch).
        Assert.Contains("showWebLink(tg, NOTIFICATIONS_SETTINGS_URL);", js);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
