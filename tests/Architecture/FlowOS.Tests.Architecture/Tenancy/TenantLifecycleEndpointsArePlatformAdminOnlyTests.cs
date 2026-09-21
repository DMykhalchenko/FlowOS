// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Tenancy;

// #5960 — /admin/tenants/{id}/suspend|activate|deactivate load the target tenant by route id with no
// ownership check, so the only thing standing between a studio Host and every other studio is the
// group's authorization policy. Host is a tenant-scoped role (DEC-075); the policy must be PlatformAdmin.
public sealed class TenantLifecycleEndpointsArePlatformAdminOnlyTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void TenantAdminEndpoints_RequirePlatformAdmin_NotAStudioPolicy()
    {
        var path = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Admin", "TenantAdminEndpoints.cs");
        var content = File.ReadAllText(path);

        Assert.Contains("RequireAuthorization(AuthorizationPolicies.PlatformAdmin)", content, StringComparison.Ordinal);
        Assert.DoesNotContain("TenantIntegrationAdminEndpoints.PolicyName", content, StringComparison.Ordinal);
        Assert.DoesNotContain("AuthorizationPolicies.StudioStaff", content, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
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
