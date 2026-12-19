using System.Text.RegularExpressions;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Guards #1272: Razor <c>[Authorize(Roles = "...")]</c> attributes must reference only current
/// facet/platform roles. Migration <c>20260616122329_MigrateLegacyRolesToFacetModel</c> renamed
/// <c>StudioOwner → Host</c> and removed <c>StudioAdmin</c>/<c>Receptionist</c>; any page still
/// gating on those role names 403s for every user, including Hosts (the role no longer exists, so
/// no one is in it). Studio settings + Telegram settings were unreachable for studio owners as a
/// result. Fails if a removed legacy role name reappears in a Web authorization attribute — use the
/// <c>StudioStaff</c> policy (inherited from <c>Admin/_Imports.razor</c>) instead.
/// </summary>
public sealed class RazorRoleAuthorizationGuardTests
{
    private static readonly string[] RemovedLegacyRoles = ["StudioOwner", "StudioAdmin", "Receptionist"];

    [Fact]
    public void WebRazorPages_DoNotAuthorizeOnRemovedLegacyRoles()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web");
        var offenders = new List<string>();

        foreach (var file in WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(text, @"Authorize\s*\(\s*Roles\s*=\s*""([^""]*)"""))
            {
                var roles = match.Groups[1].Value
                    .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

                foreach (var role in roles)
                {
                    if (RemovedLegacyRoles.Contains(role, StringComparer.Ordinal))
                        offenders.Add($"{Path.GetFileName(file)} → [Authorize(Roles = \"{match.Groups[1].Value}\")]");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Razor pages authorize on roles removed by the facet migration (gate on the StudioStaff "
                + "policy or a current FlowOSRoles facet instead):\n" + string.Join("\n", offenders));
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
