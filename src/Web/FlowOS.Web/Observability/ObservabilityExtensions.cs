using System.Reflection;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace FlowOS.Web.Observability;

internal static class ObservabilityExtensions
{
    private const string ServiceName = "FlowOS.Web";

    internal static IServiceCollection AddFlowOsObservability(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var otlpEndpoint = configuration["Observability:OtlpEndpoint"];
        var otlpApiKey = configuration["Observability:OtlpApiKey"];
        var version = typeof(ObservabilityExtensions).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

        // The Aspire dashboard's OTLP endpoint can require an x-otlp-api-key header (Dashboard:Otlp:AuthMode=ApiKey,
        // used in staging — see deployment.md). Unset locally where the dashboard runs unsecured.
        void ConfigureOtlp(OpenTelemetry.Exporter.OtlpExporterOptions o)
        {
            o.Endpoint = new Uri(otlpEndpoint!);
            if (!string.IsNullOrWhiteSpace(otlpApiKey))
                o.Headers = $"x-otlp-api-key={otlpApiKey}";
        }

        services.AddOpenTelemetry()
            .ConfigureResource(r => r
                .AddService("FlowOS.Web", serviceVersion: version)
                .AddTelemetrySdk()
                .AddEnvironmentVariableDetector())
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddSource("FlowOS.Telegram")
                    .AddSource("Npgsql");

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    tracing.AddOtlpExporter(ConfigureOtlp);
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter("Npgsql");

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    metrics.AddOtlpExporter(ConfigureOtlp);
            })
            .WithLogging(
                logging =>
                {
                    if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                        logging.AddOtlpExporter(ConfigureOtlp);
                },
                options =>
                {
                    // Defaults are all false — exported LogRecords would carry no rendered message
                    // body, appearing empty in the dashboard despite "exporting successfully" (#2112).
                    options.IncludeFormattedMessage = true;
                    options.IncludeScopes = true;
                    options.ParseStateValues = true;
                });

        return services;
    }
}
