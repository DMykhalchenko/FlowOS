using FlowOS.Web.Badges;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class BadgeEndpointsTests
{
    [Theory]
    [InlineData(HealthStatus.Healthy, "live", "brightgreen")]
    [InlineData(HealthStatus.Degraded, "degraded", "yellow")]
    [InlineData(HealthStatus.Unhealthy, "unhealthy", "red")]
    public void BuildShieldsBadge_MapsStatusToMessageAndColor(
        HealthStatus status, string expectedMessage, string expectedColor)
    {
        var badge = BadgeEndpoints.BuildShieldsBadge(status);

        Assert.Equal(1, badge.SchemaVersion);
        Assert.Equal("health", badge.Label);
        Assert.Equal(expectedMessage, badge.Message);
        Assert.Equal(expectedColor, badge.Color);
    }

    [Fact]
    public void ShieldsBadge_SerializesToCamelCaseJson()
    {
        var badge = new ShieldsBadge(1, "health", "live", "brightgreen");
        var json = System.Text.Json.JsonSerializer.Serialize(badge);

        Assert.Contains("\"schemaVersion\":1", json);
        Assert.Contains("\"label\":\"health\"", json);
        Assert.Contains("\"message\":\"live\"", json);
        Assert.Contains("\"color\":\"brightgreen\"", json);
    }
}
