// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Telegram.Application;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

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
        // Traces/metrics only — logs go through Serilog's own OTLP sink (ConfigureSerilogOtlpSink
        // below), not this pipeline: Program.cs's UseSerilog(...) replaces the default
        // ILoggerFactory providers, so an OpenTelemetry .WithLogging(...) provider registered here
        // would never actually receive anything (#2119).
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
                    // #9384 — the «Меню» load: a root span and one child per awaited step, so the Npgsql spans of its reads have a parent.
                    .AddSource(MenuTelemetry.SourceName)
                    .AddSource("Npgsql")
                    // #11551 — before the exporter: a gift's link is its credential and must not reach a trace.
                    .AddProcessor(new SecretPathActivityProcessor());

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    tracing.AddOtlpExporter(ConfigureOtlp);
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter("Npgsql")
                    // #3948 — the first app-owned meter. Every periodic worker's liveness (silence
                    // seconds, staleness flag, tick counter) reaches the Aspire dashboard through it;
                    // without it a worker sweep is neither a metric, nor a span, nor a health check.
                    .AddMeter(WorkerHeartbeatRegistry.MeterName)
                    .AddMeter(OutboxDrainer.MeterName)
                    // #7239 — circuit lifecycle: server events, disconnect gaps, browser-reported reconnect episodes.
                    .AddMeter(CircuitTelemetry.MeterName)
                    // #7244 — the Telegram update counters and the Mini App auth counter were created on this meter and never exported: it was only a tracing source.
                    .AddMeter(TelegramUpdateDispatcher.MeterName)
                    // #9893 — the help centre's «Чи допомогла стаття?» answers.
                    .AddMeter(FlowOS.Web.Help.HelpTelemetry.MeterName);

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    metrics.AddOtlpExporter(ConfigureOtlp);
            });

        return services;
    }

    // #5394 — wraps the raw write two ways: (1) a sink Emit failure repeats on every flush of a
    // periodic-batching sink (e.g. the OTLP exporter retrying against a dead endpoint for the whole
    // length of an outage), so without dedup the exact incident this exists to surface floods stderr
    // instead; (2) SelfLog's own contract is that nothing catches what its callback throws, so a
    // write failure (a closed stderr, a broken pipe) must not escape onto whatever thread invoked it —
    // there is nowhere left to report a failure in the failure-reporting path itself.
    internal static Action<string> BuildSelfLogWriter(Action<string> write)
    {
        string? lastMessage = null;
        return message =>
        {
            if (message == lastMessage)
                return;
            lastMessage = message;
            try
            {
                write(message);
            }
            catch
            {
                // See above: this IS the diagnostic channel of last resort.
            }
        };
    }

    // The actual log export path (Program.cs's UseSerilog(...) owns ILoggerFactory entirely).
    // Separate config keys from the tracing/metrics exporter above only in that both must be kept
    // in sync by hand — there's no single shared OTel pipeline for logs in this app (#2119).
    internal static LoggerConfiguration ConfigureSerilogOtlpSink(LoggerConfiguration cfg, IConfiguration configuration)
    {
        var otlpEndpoint = configuration["Observability:OtlpEndpoint"];
        var otlpApiKey = configuration["Observability:OtlpApiKey"];
        if (string.IsNullOrWhiteSpace(otlpEndpoint))
            return cfg;

        return cfg.WriteTo.OpenTelemetry(o =>
        {
            o.Endpoint = otlpEndpoint;
            o.Protocol = Serilog.Sinks.OpenTelemetry.OtlpProtocol.Grpc;
            o.ResourceAttributes = new Dictionary<string, object> { ["service.name"] = ServiceName };
            if (!string.IsNullOrWhiteSpace(otlpApiKey))
                o.Headers["x-otlp-api-key"] = otlpApiKey;
        });
    }
}
