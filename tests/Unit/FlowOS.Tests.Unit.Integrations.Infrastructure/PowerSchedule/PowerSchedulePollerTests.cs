// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.PowerSchedule;

public sealed class PowerSchedulePollerTests
{
    private static readonly string GoodFile = OutageDataUaParserTests.File("{\"GPV1.1\":" + OutageDataUaParserTests.Queue((19, "no")) + "}");

    private static (PowerSchedulePoller Poller, StubHttpMessageHandler Http, RecordingSnapshots Snapshots) Build(
        bool flagOn, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var http = new StubHttpMessageHandler(respond);
        var snapshots = new RecordingSnapshots();
        var options = Options.Create(new OutageDataUaOptions { BaseAddress = "https://example.test/data/", Regions = ["kyiv", "odesa"] });
        var poller = new PowerSchedulePoller(new HandlerFactory(http), snapshots, new Gate(flagOn), options, NullLogger<PowerSchedulePoller>.Instance);
        return (poller, http, snapshots);
    }

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    // #12325: the source is the owner's choice and NOTICE names it; a change of address is a change of both.
    [Fact]
    public void TheDefaultSource_IsTheRepositoryTheOwnerChose() =>
        Assert.Equal("https://raw.githubusercontent.com/uapowerguardkit/outage-data-ua/main/data/", new OutageDataUaOptions().BaseAddress);

    [Fact]
    public async Task WithTheFlagOff_NothingIsFetched()
    {
        var (poller, http, snapshots) = Build(false, _ => Ok(GoodFile));

        await poller.PollAsync(CancellationToken.None);

        Assert.Empty(http.Requests);
        Assert.Empty(snapshots.Held);
    }

    [Fact]
    public async Task WithTheFlagOn_EachRegionIsFetchedOnce_AndHeld()
    {
        var (poller, http, snapshots) = Build(true, r => Ok(r.RequestUri!.AbsolutePath.EndsWith("odesa.json", StringComparison.Ordinal)
            ? OutageDataUaParserTests.File("{\"GPV1.1\":" + OutageDataUaParserTests.Queue() + "}", regionId: "odesa")
            : GoodFile));

        await poller.PollAsync(CancellationToken.None);

        Assert.Equal(["/data/kyiv.json", "/data/odesa.json"], http.Requests.Select(r => r.RequestUri!.AbsolutePath));
        Assert.Equal(["kyiv", "odesa"], snapshots.Held.Keys.Order());
    }

    [Fact]
    public async Task AFailingSource_KeepsTheLastGoodSnapshot()
    {
        var fail = false;
        var (poller, _, snapshots) = Build(true, _ => fail ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : Ok(GoodFile));
        await poller.PollAsync(CancellationToken.None);
        var before = snapshots.Held["kyiv"];

        fail = true;
        await poller.PollAsync(CancellationToken.None);

        Assert.Same(before, snapshots.Held["kyiv"]);
    }

    [Fact]
    public async Task ADriftedFile_KeepsTheLastGoodSnapshot_InsteadOfReplacingItWithNothing()
    {
        var drifted = false;
        var (poller, _, snapshots) = Build(true, _ => Ok(drifted ? OutageDataUaParserTests.File("{}", schema: "2.0.0") : GoodFile));
        await poller.PollAsync(CancellationToken.None);
        var before = snapshots.Held["kyiv"];

        drifted = true;
        await poller.PollAsync(CancellationToken.None);

        Assert.Same(before, snapshots.Held["kyiv"]);
    }

    [Fact]
    public void ThePowerScheduleTypes_RaiseNoEvent_AndHandleNone()
    {
        var types = typeof(PowerSchedulePoller).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(PowerSchedulePoller).Namespace)
            .ToList();

        Assert.NotEmpty(types);
        Assert.DoesNotContain(types, t => typeof(FlowOS.BuildingBlocks.Infrastructure.Outbox.IOutboxEventHandler).IsAssignableFrom(t));
        Assert.DoesNotContain(types, t => t.Name.Contains("Notification", StringComparison.Ordinal));
    }

    private sealed class Gate(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on && flag == ReleaseFlags.IntegrationsPowerSchedule;
    }

    private sealed class RecordingSnapshots : IPowerScheduleSnapshots
    {
        public Dictionary<string, PowerRegionSchedule> Held { get; } = [];

        public PowerRegionSchedule? Get(string regionId) => Held.GetValueOrDefault(regionId);

        public void Set(PowerRegionSchedule schedule) => Held[schedule.RegionId] = schedule;
    }

    private sealed class HandlerFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
