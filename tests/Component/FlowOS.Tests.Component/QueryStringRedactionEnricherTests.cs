// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Observability;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Component;

// #7215 — the lines under test are ASP.NET Core's, not ours, so the events are produced the way the host
// produces them: through Microsoft.Extensions.Logging with the hosting diagnostics message template, into a
// Serilog pipeline carrying the enricher. Asserting on the RENDERED message is the point — it is what the
// console and OTLP sinks ship, and a property rewritten too late would leave it untouched.
public sealed class QueryStringRedactionEnricherTests
{
    private const string Secret = "s3cr3t-verify-token";

    private const string RequestStartingTemplate =
        "Request starting {Protocol} {Method} {Scheme}://{Host}{PathBase}{Path}{QueryString} - {ContentType} {ContentLength}";

    [Theory]
    [InlineData("?hub.mode=subscribe&hub.verify_token=" + Secret + "&hub.challenge=1")]
    [InlineData("?hub_mode=subscribe&hub_verify_token=" + Secret)]
    [InlineData("?code=" + Secret + "&state=" + Secret)]
    public void RequestStartingLine_CarriesNoQueryValue(string queryString)
    {
        var rendered = RenderRequestStarting(queryString, redact: true);

        Assert.DoesNotContain(Secret, rendered);
        Assert.Contains(QueryStringRedactionEnricher.Mask, rendered);
    }

    [Fact]
    public void RequestStartingLine_CarriesTheSecret_WithoutTheEnricher()
    {
        var rendered = RenderRequestStarting("?hub_verify_token=" + Secret, redact: false);

        Assert.Contains(Secret, rendered);
    }

    [Theory]
    [InlineData("?hub.mode=subscribe&hub.verify_token=abc", "?hub.mode=***&hub.verify_token=***")]
    [InlineData("?token=a=b&flag", "?token=***&flag")]
    [InlineData("?empty=", "?empty=***")]
    [InlineData("a=1&b=2", "a=***&b=***")]
    public void Redact_KeepsNamesAndDropsValues(string query, string expected)
    {
        Assert.Equal(expected, QueryStringRedactionEnricher.Redact(query));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?flag")]
    public void QueryWithoutValues_IsLeftAsWritten(string queryString)
    {
        var rendered = RenderRequestStarting(queryString, redact: true);

        Assert.Equal(RenderRequestStarting(queryString, redact: false), rendered);
    }

    private static string RenderRequestStarting(string queryString, bool redact)
    {
        var events = new List<LogEvent>();
        var configuration = new LoggerConfiguration().WriteTo.Sink(new CollectingSink(events));
        if (redact)
        {
            configuration = configuration.Enrich.With<QueryStringRedactionEnricher>();
        }

        using var serilog = configuration.CreateLogger();
        using var factory = new SerilogLoggerFactory(serilog);
        factory.CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics").LogInformation(
            RequestStartingTemplate,
            "HTTP/1.1", "GET", "https", "example.test", string.Empty, "/messenger/webhook", queryString, null, null);

        return Assert.Single(events).RenderMessage();
    }

    private sealed class CollectingSink(List<LogEvent> events) : Serilog.Core.ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Add(logEvent);
    }
}
