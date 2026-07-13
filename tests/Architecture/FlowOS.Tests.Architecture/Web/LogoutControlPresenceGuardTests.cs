using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #791: the authenticated workspace shell must expose a sign-out control.
/// The backend endpoint (<c>POST /account/logout</c>) always existed, but no UI affordance did,
/// so users could not end their session. This test fails if the logout form disappears from the
/// composed shell.
///
/// #2609 moved the form out of MainLayout.razor into FlowAccountMenu.razor (the header's account
/// popover) — the guard now checks the COMPOSITION across both files instead of one: MainLayout
/// must render the menu only for signed-in users, and the menu itself must carry the form. Either
/// file alone can no longer prove #791's intent; together they still do.
/// </summary>
public sealed class LogoutControlPresenceGuardTests
{
    private static readonly string MainLayout = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Layout", "MainLayout.razor");

    private static readonly string FlowAccountMenu = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowAccountMenu.razor");

    private static readonly Regex LogoutForm = new(
        @"<form[^>]*method\s*=\s*""post""[^>]*action\s*=\s*""/account/logout""" +
        @"|<form[^>]*action\s*=\s*""/account/logout""[^>]*method\s*=\s*""post""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AccountMenuUsage = new(
        @"<FlowAccountMenu\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void AccountMenu_ExposesASignOutControl()
    {
        var menuMarkup = File.ReadAllText(FlowAccountMenu);

        Assert.True(
            LogoutForm.IsMatch(menuMarkup),
            "FlowAccountMenu.razor must expose a sign-out control — a " +
            "<form method=\"post\" action=\"/account/logout\"> (#791, relocated by #2609).");
    }

    [Fact]
    public void WorkspaceShell_RendersTheAccountMenu_OnlyForSignedInUsers()
    {
        var shellMarkup = File.ReadAllText(MainLayout);

        var match = AccountMenuUsage.Match(shellMarkup);
        Assert.True(
            match.Success,
            "The workspace shell (MainLayout.razor) must render <FlowAccountMenu>, the header's " +
            "sign-out surface (#791, #2609).");

        // Enforce the intent of #791 — the control renders only for signed-in users — without
        // pinning a single source ordering: the usage may sit in any <Authorized> block, as long
        // as it is never inside a <NotAuthorized> block.
        Assert.True(
            IsInsideBlock(shellMarkup, match.Index, "<Authorized>", "</Authorized>"),
            "<FlowAccountMenu> must live inside an <Authorized> block so its sign-out control only " +
            "renders for signed-in users (#791).");

        Assert.False(
            IsInsideBlock(shellMarkup, match.Index, "<NotAuthorized>", "</NotAuthorized>"),
            "<FlowAccountMenu> must never render for signed-out users — keep it out of any " +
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
