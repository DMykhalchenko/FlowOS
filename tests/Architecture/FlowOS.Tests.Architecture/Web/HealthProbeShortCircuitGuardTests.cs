// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// net11 task P5 (#11838) - the two probes hit every few seconds answer from the routing step; the two operator
/// reads keep the whole pipeline, so their output still carries the correlation id and the request log.
/// </summary>
public sealed class HealthProbeShortCircuitGuardTests : IDisposable
{
    private readonly ScopeGraphWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    // The metadata type is internal to the framework, so it is found by name. ASP.NET 10 attaches a ShortCircuitMetadata;
    // ASP.NET 11 attaches a ShortCircuitAttribute (an IShortCircuitMetadata), and the nightly net11 canary caught the rename.
    private static bool IsShortCircuitMetadata(object metadata)
    {
        var type = metadata.GetType();
        return type.Name is "ShortCircuitMetadata" or "ShortCircuitAttribute"
            || type.GetInterfaces().Any(i => i.Name == "IShortCircuitMetadata");
    }

    private bool ShortCircuits(string route)
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText == route)
            .ToList();
        Assert.NotEmpty(endpoints);
        return endpoints.All(e => e.Metadata.Any(IsShortCircuitMetadata));
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public void AProbeAnswersFromTheRoutingStep(string route) => Assert.True(ShortCircuits(route), route);

    [Theory]
    [InlineData("/health/deep")]
    [InlineData("/health/migrations")]
    public void AnOperatorReadKeepsTheWholePipeline(string route) => Assert.False(ShortCircuits(route), route);
}
