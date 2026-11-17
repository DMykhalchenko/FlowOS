// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Security;

// DEC-279 D27-A2 (#7482) — «a single tenant_id claim is no longer enough»: with «Доступи» several accounts of a space exist, so each studio list group holds the StudioStaff role policy
// (an owner and an administrator both hold Host). A group left on a bare RequireAuthorization() admits any signed-in account that carries the claim.
public sealed class StudioListGroupsRequireTheStaffRoleTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Theory]
    [InlineData("src/Web/FlowOS.Web/CRM/ClientEndpoints.cs", "app.MapGroup(\"/clients\")")]
    [InlineData("src/Web/FlowOS.Web/Booking/BookingEndpoints.cs", "app.MapGroup(\"/bookings\")")]
    [InlineData("src/Web/FlowOS.Web/Booking/BookingEndpoints.cs", "app.MapGroup(\"/bookings/waitlist\")")]
    [InlineData("src/Web/FlowOS.Web/Shop/ShopEndpoints.cs", "app.MapGroup(\"/orders\")")]
    public void TheGroup_RequiresTheStaffRolePolicy(string file, string group)
    {
        var line = File.ReadAllLines(Path.Combine(RepoRoot, file)).Single(l => l.Contains(group, StringComparison.Ordinal));

        Assert.Contains("RequireAuthorization(AuthorizationPolicies.StudioStaff)", line, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePeopleClient_AsksTheStaffGuardBeforeItReadsOrChangesASpacesList()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/People/PeopleClient.cs"));

        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(text, @"_staff\.IsStaffOfAsync\(tenantId").Count);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
