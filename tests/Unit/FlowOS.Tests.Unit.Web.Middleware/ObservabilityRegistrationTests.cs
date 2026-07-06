using FlowOS.Web.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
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

    // Staging's Aspire dashboard OTLP endpoint requires an x-otlp-api-key header (Dashboard:Otlp:AuthMode=ApiKey);
    // the pipeline must still build when a key is configured alongside the endpoint.
    [Fact]
    public void AddFlowOsObservability_BuildsProvider_WithOtlpApiKey()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Observability:OtlpEndpoint"] = "http://localhost:18889",
            ["Observability:OtlpApiKey"] = "test-key"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFlowOsObservability(configuration);

        using var provider = services.BuildServiceProvider();

        var hosted = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>();
        Assert.NotNull(hosted);
    }

    // #2119: log export actually goes through Serilog's own OTLP sink (Program.cs's UseSerilog
    // replaces the default ILoggerFactory providers, so AddFlowOsObservability's OpenTelemetry
    // .WithLogging(...) — if it existed — would never receive anything). Staging's Aspire dashboard
    // requires the x-otlp-api-key header on this sink specifically; omitting it silently rejects
    // every log export rather than throwing, so this must build cleanly with the key wired in.
    [Theory]
    [InlineData(null, null)]
    [InlineData("http://localhost:18889", null)]
    [InlineData("http://localhost:18889", "test-key")]
    public void ConfigureSerilogOtlpSink_BuildsLogger_RegardlessOfEndpointOrApiKey(string? endpoint, string? apiKey)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Observability:OtlpEndpoint"] = endpoint,
            ["Observability:OtlpApiKey"] = apiKey,
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var cfg = new LoggerConfiguration();
        ObservabilityExtensions.ConfigureSerilogOtlpSink(cfg, configuration);

        using var logger = cfg.CreateLogger();
        logger.Information("smoke test");
    }
}
