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
        var authorizedIndex = markup.IndexOf("<Authorized>", StringComparison.OrdinalIgnoreCase);
        var notAuthorizedIndex = markup.IndexOf("<NotAuthorized>", StringComparison.OrdinalIgnoreCase);

        Assert.True(
            authorizedIndex >= 0 && formIndex > authorizedIndex &&
            (notAuthorizedIndex < 0 || formIndex < notAuthorizedIndex),
            "The sign-out control must live inside the <Authorized> block so it only renders for " +
            "signed-in users (#791).");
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
