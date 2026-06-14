using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #791: the authenticated workspace shell must expose a sign-out control.
/// The backend endpoint (<c>POST /account/logout</c>) always existed, but no UI affordance did,
/// so users could not end their session. This test fails if the logout form is removed from the
/// main layout's authenticated header.
/// </summary>
public sealed class LogoutControlPresenceGuardTests
{
    private static readonly string MainLayout = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Layout", "MainLayout.razor");

    private static readonly Regex LogoutForm = new(
        @"<form[^>]*method\s*=\s*""post""[^>]*action\s*=\s*""/account/logout""" +
        @"|<form[^>]*action\s*=\s*""/account/logout""[^>]*method\s*=\s*""post""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void WorkspaceShell_ExposesASignOutControl()
    {
        var markup = File.ReadAllText(MainLayout);

        Assert.True(
            LogoutForm.IsMatch(markup),
            "The workspace shell (MainLayout.razor) must expose a sign-out control — a " +
            "<form method=\"post\" action=\"/account/logout\"> in the authenticated header (#791).");

        var formIndex = markup.IndexOf("/account/logout", StringComparison.OrdinalIgnoreCase);

        // Enforce the intent of #791 — the control renders only for signed-in users — without
        // pinning a single source ordering: the form may sit in any <Authorized> block (e.g. its
        // own, so it can anchor the far right of the header), as long as it is never inside a
        // <NotAuthorized> block.
        Assert.True(
            IsInsideBlock(markup, formIndex, "<Authorized>", "</Authorized>"),
            "The sign-out control must live inside an <Authorized> block so it only renders for " +
            "signed-in users (#791).");

        Assert.False(
            IsInsideBlock(markup, formIndex, "<NotAuthorized>", "</NotAuthorized>"),
            "The sign-out control must never render for signed-out users — keep it out of any " +
            "<NotAuthorized> block (#791).");
    }

    // "<Authorized>" is not a substring of "<NotAuthorized>" (nor "</Authorized>" of
    // "</NotAuthorized>"), so matching the full tags cleanly distinguishes the two block types.
    private static bool IsInsideBlock(string markup, int index, string openTag, string closeTag)
    {
        var searchFrom = 0;
        while (true)
        {
            var open = markup.IndexOf(openTag, searchFrom, StringComparison.OrdinalIgnoreCase);
            if (open < 0)
                return false;

            var close = markup.IndexOf(closeTag, open + openTag.Length, StringComparison.OrdinalIgnoreCase);
            if (close < 0)
                return false;

            if (index > open && index < close)
                return true;

            searchFrom = close + closeTag.Length;
        }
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
