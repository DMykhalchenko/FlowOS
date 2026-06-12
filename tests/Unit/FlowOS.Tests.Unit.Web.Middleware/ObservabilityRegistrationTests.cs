using FlowOS.Web.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class ObservabilityRegistrationTests
{
    // The OTLP exporter is gated on Observability:OtlpEndpoint and must be a no-op when unset;
    // the OpenTelemetry pipeline (traces + metrics) must register and build either way (#1002).
    [Theory]
    [InlineData(null)]
    [InlineData("http://localhost:18889")]
    public void AddFlowOsObservability_BuildsProvider_WithAndWithoutEndpoint(string? endpoint)
    {
        var settings = endpoint is null
            ? new Dictionary<string, string?>()
            : new Dictionary<string, string?> { ["Observability:OtlpEndpoint"] = endpoint };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFlowOsObservability(configuration);

        using var provider = services.BuildServiceProvider();

        // Resolving the OpenTelemetry hosted services forces pipeline construction (bad meter/source
        // names or exporter config would throw here).
        var hosted = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>();
        Assert.NotNull(hosted);
    }
}
