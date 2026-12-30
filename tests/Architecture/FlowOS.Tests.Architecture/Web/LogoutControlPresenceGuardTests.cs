using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #791: the authenticated workspace shell must expose a sign-out control.
/// The backend endpoint (<c>POST /account/logout</c>) always existed, but no UI affordance did,
/// so users could not end their session. This test fails if the logout form disappears from the
/// composed shell.
///
/// #2609 moved the form out of MainLayout.razor into FlowAccountMenu.razor (the header's account
/// popover) — the guard checks the COMPOSITION across files instead of one. D46-N2 (#7655) turned the avatar into
/// a link, and D52-N12 (#8861) points it at the person's part of «Меню» (LauncherSheet.razor), which now carries the form;
/// `/me/account` only redirects there and stays [Authorize]d. MainLayout must render the avatar link only for signed-in
/// users. No single file proves #791's intent; together they still do.
/// </summary>
public sealed class LogoutControlPresenceGuardTests
{
    private static readonly string MainLayout = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Layout", "MainLayout.razor");

    private static readonly string LauncherSheet = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "LauncherSheet.razor");

    private static readonly string PersonCard = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "PersonCard.razor");

    private static readonly string AccountPage = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "AccountPage.razor");

    private static readonly Regex LogoutForm = new(
        @"<form[^>]*method\s*=\s*""post""[^>]*action\s*=\s*""/account/logout""" +
        @"|<form[^>]*action\s*=\s*""/account/logout""[^>]*method\s*=\s*""post""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AccountMenuUsage = new(
        @"<FlowAccountMenu\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void ThePersonsPartOfTheMenu_ExposesASignOutControl()
    {
        // The web's sheet takes no OnSignOut, so the card's form is the one that is posted (#13842).
        Assert.Matches(@"<PersonCard\b(?![^>]*OnSignOut)", File.ReadAllText(LauncherSheet));

        Assert.True(
            LogoutForm.IsMatch(File.ReadAllText(PersonCard)),
            "PersonCard.razor (the person's part of «Меню», where the avatar leads) must expose a sign-out control — a " +
            "<form method=\"post\" action=\"/account/logout\"> (#791, relocated by #2609, #7655 and #8861).");
    }

    [Fact]
    public void AccountPage_IsOnlyReachableWhenSignedIn()
    {
        Assert.Contains("@attribute [Authorize]", File.ReadAllText(WebSources.Resolve(AccountPage)));
    }

    [Fact]
    public void WorkspaceShell_RendersTheAccountMenu_OnlyForSignedInUsers()
    {
        var shellMarkup = File.ReadAllText(MainLayout);

        var match = AccountMenuUsage.Match(shellMarkup);
        Assert.True(
            match.Success,
            "The workspace shell (MainLayout.razor) must render <FlowAccountMenu>, the header's " +
            "way to the sign-out surface (#791, #2609, #7655).");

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
