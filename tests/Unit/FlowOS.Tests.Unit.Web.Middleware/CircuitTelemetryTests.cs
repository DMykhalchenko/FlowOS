using System.Diagnostics.Metrics;
using FlowOS.Web.Observability;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class CircuitTelemetryTests
{
    private sealed record Measurement(string Instrument, double Value, Dictionary<string, object?> Tags);

    private static List<Measurement> Collect(Action act)
    {
        var seen = new List<Measurement>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == CircuitTelemetry.MeterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) =>
            seen.Add(new Measurement(i.Name, v, tags.ToArray().ToDictionary(t => t.Key, t => t.Value))));
        listener.SetMeasurementEventCallback<double>((i, v, tags, _) =>
            seen.Add(new Measurement(i.Name, v, tags.ToArray().ToDictionary(t => t.Key, t => t.Value))));
        listener.Start();
        act();
        return seen;
    }

    [Fact]
    public void Handler_CountsEachLifecycleEvent_AndTimesTheDisconnectGap()
    {
        var handler = new CircuitLifecycleHandler(NullLogger<CircuitLifecycleHandler>.Instance);

        var seen = Collect(() =>
        {
            handler.OnCircuitOpenedAsync(null!, default).GetAwaiter().GetResult();
            handler.OnConnectionDownAsync(null!, default).GetAwaiter().GetResult();
            handler.OnConnectionUpAsync(null!, default).GetAwaiter().GetResult();
            handler.OnCircuitClosedAsync(null!, default).GetAwaiter().GetResult();
        });

        var events = seen.Where(m => m.Instrument == "flowos_circuit_events_total")
            .Select(m => (string)m.Tags["event"]!).ToArray();
        Assert.Equal(["opened", "connection_down", "connection_up", "closed"], events);
        Assert.Single(seen, m => m.Instrument == "flowos_circuit_disconnect_seconds");
        Assert.Single(seen, m => m.Instrument == "flowos_circuit_lifetime_seconds");
    }

    [Fact]
    public void Handler_FirstConnectionUp_RecordsNoDisconnectGap()
    {
        var handler = new CircuitLifecycleHandler(NullLogger<CircuitLifecycleHandler>.Instance);

        var seen = Collect(() => handler.OnConnectionUpAsync(null!, default).GetAwaiter().GetResult());

        Assert.DoesNotContain(seen, m => m.Instrument == "flowos_circuit_disconnect_seconds");
    }

    [Theory]
    [InlineData("recovered")]
    [InlineData("rejected")]
    [InlineData("resume-failed")]
    [InlineData("unanswered")]
    public void Accept_KnownOutcome_RecordsEpisodeWithLowCardinalityTags(string outcome)
    {
        var report = new CircuitClientReport(outcome, 2500, true, false, true);

        var accepted = false;
        var seen = Collect(() => accepted = CircuitTelemetryEndpoints.Accept(report));

        Assert.True(accepted);
        var episode = Assert.Single(seen, m => m.Instrument == "flowos_circuit_client_episodes_total");
        Assert.Equal(outcome, episode.Tags["outcome"]);
        Assert.Equal(true, episode.Tags["banner"]);
        Assert.Equal(4, episode.Tags.Count);
        var seconds = Assert.Single(seen, m => m.Instrument == "flowos_circuit_client_episode_seconds");
        Assert.Equal(2.5, seconds.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("user-12345")]
    public void Accept_UnknownOutcome_IsRefusedAndRecordsNothing(string? outcome)
    {
        var accepted = true;
        var seen = Collect(() => accepted = CircuitTelemetryEndpoints.Accept(
            new CircuitClientReport(outcome, 100, false, false, false)));

        Assert.False(accepted);
        Assert.Empty(seen);
    }

    [Fact]
    public void Accept_NoBody_IsRefused() => Assert.False(CircuitTelemetryEndpoints.Accept(null));

    [Fact]
    public void Accept_ClampsAnAbsurdDuration()
    {
        var seen = Collect(() => CircuitTelemetryEndpoints.Accept(
            new CircuitClientReport("recovered", int.MaxValue, false, false, false)));

        Assert.Equal(600.0, seen.Single(m => m.Instrument == "flowos_circuit_client_episode_seconds").Value);
    }

    [Fact]
    public async Task Probe_AnswersTrue_SoTheClientCanTimeTheRoundTrip()
    {
        Assert.True(await CircuitProbe.Ping());
    }
}
