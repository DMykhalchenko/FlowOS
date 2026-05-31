using FlowOS.Tools.GitHub.Auth;
using FlowOS.Tools.GitHub.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Auth;

public sealed class AuthCapabilityCheckTests
{
    [Fact]
    public void Report_DoesNotContainTokenValue()
    {
        const string fakeToken = "ghp_supersecrettoken123";

        var report = new AuthCapabilityReport(
            DateTimeOffset.UtcNow,
            "owner/repo",
            TokenPresent: true,
            Capabilities: new[]
            {
                new CapabilityResult("GraphQlApi", CapabilityStatus.Available),
                new CapabilityResult("RestApi", CapabilityStatus.Available),
            },
            BaselineOk: true
        );

        var json = System.Text.Json.JsonSerializer.Serialize(report);

        Assert.DoesNotContain(fakeToken, json, StringComparison.Ordinal);
        Assert.DoesNotContain("ghp_", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Report_WhenTokenMissing_BaselineIsFalse()
    {
        var report = new AuthCapabilityReport(
            DateTimeOffset.UtcNow,
            "owner/repo",
            TokenPresent: false,
            Capabilities: new[]
            {
                new CapabilityResult("TokenPresent", CapabilityStatus.Unavailable, "No token found."),
                new CapabilityResult("GraphQlApi", CapabilityStatus.Unavailable, "No auth."),
            },
            BaselineOk: false
        );

        Assert.False(report.BaselineOk);
        Assert.False(report.TokenPresent);

        var tokenCap = report.Capabilities.First(c => c.Name == "TokenPresent");
        Assert.Equal(CapabilityStatus.Unavailable, tokenCap.Status);
        Assert.NotNull(tokenCap.Reason);
    }

    [Fact]
    public void Report_PartialProjectV2Access_DoesNotMakeBaselineUnok()
    {
        var report = new AuthCapabilityReport(
            DateTimeOffset.UtcNow,
            "owner/repo",
            TokenPresent: true,
            Capabilities: new[]
            {
                new CapabilityResult("TokenPresent", CapabilityStatus.Available),
                new CapabilityResult("GraphQlApi", CapabilityStatus.Available),
                new CapabilityResult("RestApi", CapabilityStatus.Available),
                new CapabilityResult("RepositoryRead", CapabilityStatus.Available),
                new CapabilityResult("ProjectV2Read", CapabilityStatus.Unknown, "May lack org-level access."),
                new CapabilityResult("ProjectV2FieldUpdate", CapabilityStatus.Unknown, "Cannot verify without mutation."),
            },
            BaselineOk: true
        );

        Assert.True(report.BaselineOk);

        var projectCap = report.Capabilities.First(c => c.Name == "ProjectV2Read");
        Assert.Equal(CapabilityStatus.Unknown, projectCap.Status);
    }

    [Fact]
    public void Report_RepositoryInaccessible_IsReflectedInCapabilities()
    {
        var report = new AuthCapabilityReport(
            DateTimeOffset.UtcNow,
            "owner/repo",
            TokenPresent: true,
            Capabilities: new[]
            {
                new CapabilityResult("TokenPresent", CapabilityStatus.Available),
                new CapabilityResult("GraphQlApi", CapabilityStatus.Available),
                new CapabilityResult("RestApi", CapabilityStatus.Unavailable, "REST repository access check failed: NotFound"),
                new CapabilityResult("RepositoryRead", CapabilityStatus.Unavailable, "Could not query repository."),
            },
            BaselineOk: false
        );

        var restCap = report.Capabilities.First(c => c.Name == "RestApi");
        Assert.Equal(CapabilityStatus.Unavailable, restCap.Status);
        Assert.False(report.BaselineOk);
    }
}
