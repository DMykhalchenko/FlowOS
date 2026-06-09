using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace FlowOS.Web.Observability;

internal static class ObservabilityExtensions
{
    internal static IServiceCollection AddFlowOsObservability(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var otlpEndpoint = configuration["Observability:OtlpEndpoint"];

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService("FlowOS.Web"))
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation();
                tracing.AddSource("FlowOS.Telegram");

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
            });

        return services;
    }
}
