// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FlowOS.Web.Badges;

internal static class BadgeEndpoints
{
    internal static IEndpointRouteBuilder MapBadgeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/badges/health", HandleHealthBadge).AllowAnonymous();
        return endpoints;
    }

    private static async Task<IResult> HandleHealthBadge(HealthCheckService healthCheckService)
    {
        var report = await healthCheckService.CheckHealthAsync(
            check => check.Tags.Contains("ready"),
            CancellationToken.None);
        return Results.Json(BuildShieldsBadge(report.Status));
    }

    internal static ShieldsBadge BuildShieldsBadge(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => new(1, "health", "live", "brightgreen"),
        HealthStatus.Degraded => new(1, "health", "degraded", "yellow"),
        _ => new(1, "health", "unhealthy", "red"),
    };
}

internal sealed record ShieldsBadge(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("color")] string Color);
