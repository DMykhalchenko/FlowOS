using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards the facet identity role model (DEC-031..033, DEC-036/037).
/// Dissolved legacy roles must not reappear in source. Host staff are not a role.
/// </summary>
public sealed class FacetRoleGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void FacetRoles_ContainsExactlyHostTeacherStudent()
    {
        Assert.Equal(3, FlowOSRoles.FacetRoles.Count);
        Assert.Contains(FlowOSRoles.Host, FlowOSRoles.FacetRoles);
        Assert.Contains(FlowOSRoles.Teacher, FlowOSRoles.FacetRoles);
        Assert.Contains(FlowOSRoles.Student, FlowOSRoles.FacetRoles);
    }

    [Fact]
    public void FacetRoles_DoesNotContainReceptionist_HostStaffIsNotARole()
    {
        // Host staff are a physical representation of the Host — not a facet, not an authz role.
        Assert.DoesNotContain("Receptionist", FlowOSRoles.FacetRoles);
        Assert.DoesNotContain("HostStaff", FlowOSRoles.FacetRoles);
    }

    [Fact]
    public void PlatformRoles_UnchangedAndDoNotOverlapWithFacets()
    {
        // DEC-319 (#7580): the sixth is «Юрист» — a RIGHT beside the four grades and BillingAdmin, not a grade and not a facet.
        Assert.Equal(6, FlowOSRoles.PlatformRoles.Count);
        Assert.Contains(FlowOSRoles.PlatformLegal, FlowOSRoles.PlatformRoles);
        Assert.Contains(FlowOSRoles.PlatformOwner, FlowOSRoles.PlatformRoles);
        Assert.Contains(FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformRoles);
        Assert.Contains(FlowOSRoles.BillingAdmin, FlowOSRoles.PlatformRoles);
        Assert.Contains(FlowOSRoles.SupportAdmin, FlowOSRoles.PlatformRoles);
        Assert.Contains(FlowOSRoles.PlatformOperator, FlowOSRoles.PlatformRoles);

        var overlap = FlowOSRoles.PlatformRoles.Intersect(FlowOSRoles.FacetRoles).ToArray();
        Assert.Empty(overlap);
    }

    [Theory]
    [InlineData("StudioOwner")]
    [InlineData("StudioAdmin")]
    [InlineData("Instructor")]
    [InlineData("Receptionist")]
    public void NoLegacyRoleNames_InAuthorizationPolicies(string legacyRole)
    {
        // Program.cs authorization policy definitions must not gate on dissolved legacy roles.
        var programCs = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Program.cs"));
        Assert.DoesNotContain($"\"{legacyRole}\"", programCs, StringComparison.Ordinal);
        Assert.DoesNotContain($"FlowOSRoles.{legacyRole}", programCs, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("StudioOwner")]
    [InlineData("StudioAdmin")]
    [InlineData("Instructor")]
    [InlineData("Receptionist")]
    public void NoLegacyRoleNames_InTenantIntegrationAdminEndpoints(string legacyRole)
    {
        var endpointsCs = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Admin", "TenantIntegrationAdminEndpoints.cs"));
        Assert.DoesNotContain($"\"{legacyRole}\"", endpointsCs, StringComparison.Ordinal);
        Assert.DoesNotContain($"FlowOSRoles.{legacyRole}", endpointsCs, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("StudioOwner")]
    [InlineData("StudioAdmin")]
    [InlineData("Instructor")]
    [InlineData("Receptionist")]
    public void NoLegacyRoleNames_InAccountProvisioning(string legacyRole)
    {
        var accountCs = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Account", "AccountEndpoints.cs"));
        Assert.DoesNotContain($"FlowOSRoles.{legacyRole}", accountCs, StringComparison.Ordinal);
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
