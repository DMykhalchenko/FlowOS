using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.LiveSignals;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7452 (A3) — a screen built on LiveComponentBase: it re-reads and re-renders on a signal, only on ITS signal, stops
// when disposed, and re-reads after a reconnect. Rendered through bUnit, so the marshalling onto the circuit
// (InvokeAsync) and the re-render are the real ones, not assumed.
public sealed class LiveComponentBaseTests : BunitContext
{
    private static readonly Guid OlenaActor = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly CircuitLiveSignals _live;

    public LiveComponentBaseTests()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", OlenaActor.ToString())], "test"));
        _live = new CircuitLiveSignals(_broker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user))), NullLogger<CircuitLiveSignals>.Instance);
        Services.AddSingleton(_live);
        Services.AddLogging();
    }

    private ValueTask Publish(LiveSignalKind kind) => _broker.PublishAsync(
        LiveSignalScope.ForActor(new PlatformActorId(OlenaActor)), new LiveSignal(kind, Guid.NewGuid()), CancellationToken.None);

    [Fact]
    public async Task ASignal_MakesTheScreenReReadAndReRender()
    {
        var cut = Render<Counter>();
        Assert.Equal("reads=1", cut.Find("p").TextContent);

        await Publish(LiveSignalKind.InboxChanged);

        cut.WaitForAssertion(() => Assert.Equal("reads=2", cut.Find("p").TextContent));
    }

    [Fact]
    public async Task ASignalOfAnotherKind_LeavesTheScreenAlone()
    {
        var cut = Render<Counter>();

        await Publish(LiveSignalKind.ConversationMessage);

        Assert.Equal("reads=1", cut.Find("p").TextContent);
    }

    [Fact]
    public async Task AfterTheScreenIsDisposed_ASignalDoesNothing_AndTheSubscriptionIsGone()
    {
        var cut = Render<Counter>();
        Assert.Equal(1, _broker.SubscriptionCount);
        var instance = cut.Instance;

        instance.Dispose(); // what Blazor calls when the component leaves the tree
        await Publish(LiveSignalKind.InboxChanged);

        Assert.Equal(0, _broker.SubscriptionCount);
        Assert.Equal(1, instance.Reads); // the one first load, and no more
    }

    // D22-L4: the outage lost signals, so after a reconnect the screen reads again without waiting for one.
    [Fact]
    public async Task AfterAReconnect_TheScreenReReadsWithoutASignal()
    {
        var cut = Render<Counter>();

        await _live.NotifyReconnectedAsync();

        cut.WaitForAssertion(() => Assert.Equal("reads=2", cut.Find("p").TextContent));
    }

    // A reload that throws must not take the broker, the other screens or the publisher down.
    [Fact]
    public async Task AReloadThatThrows_DoesNotEscapeThePublisher()
    {
        var cut = Render<Counter>(p => p.Add(c => c.FailOnReload, true));

        await Publish(LiveSignalKind.InboxChanged); // does not throw

        Assert.Equal(1, cut.Instance.Reads);
    }

    // The reload is the screen's work, not the publisher's: it is a query, and the publisher is an outbox handler that
    // the drain runs before the next one. A reload awaited by the publisher would put every open screen's query — and a
    // slow or hung one — in front of every notification.
    [Fact]
    public async Task ASlowReload_DoesNotHoldThePublisher_AndThenRendersWhenItFinishes()
    {
        var gate = new TaskCompletionSource();
        var cut = Render<Counter>(p => p.Add(c => c.ReloadGate, gate.Task));

        await Publish(LiveSignalKind.InboxChanged).AsTask().WaitAsync(TimeSpan.FromSeconds(2)); // returned although the reload waits
        Assert.Equal("reads=1", cut.Find("p").TextContent);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("reads=2", cut.Find("p").TextContent));
    }

    // Found by driving the real screen (A6, #7459): a signal is published by the OUTBOX DRAIN, whose thread carries the process's default culture
    // — not the circuit's. The reload ran on the circuit but under that ambient culture, so after the first live update every localized
    // string on the screen turned English in the middle of a Ukrainian session. The component must render in the culture it was opened in.
    [Fact]
    public async Task AReloadTriggeredFromAnotherThread_RendersInTheCultureTheScreenWasOpenedIn()
    {
        var before = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture);
        var uk = System.Globalization.CultureInfo.GetCultureInfo("uk-UA");
        System.Globalization.CultureInfo.CurrentCulture = uk;
        System.Globalization.CultureInfo.CurrentUICulture = uk;
        try
        {
            var cut = Render<CultureProbe>();
            Assert.Equal("uk-UA", cut.Find("p").TextContent);

            // The publisher's thread: another culture, as the drain worker's is.
            await Task.Run(async () =>
            {
                var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
                System.Globalization.CultureInfo.CurrentCulture = en;
                System.Globalization.CultureInfo.CurrentUICulture = en;
                await Publish(LiveSignalKind.InboxChanged);
            });

            cut.WaitForAssertion(() => Assert.Equal("uk-UA|reloaded", cut.Find("p").TextContent));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before.CurrentCulture;
            System.Globalization.CultureInfo.CurrentUICulture = before.CurrentUICulture;
        }
    }

    private sealed class CultureProbe : LiveComponentBase
    {
        private string _text = string.Empty;

        protected override async Task OnInitializedAsync()
        {
            _text = System.Globalization.CultureInfo.CurrentUICulture.Name;
            await ReloadOnAsync(LiveSignalKind.InboxChanged, ReloadAsync);
        }

        // What a screen does on a signal: re-read, and build its strings while rendering — under whatever culture is ambient.
        private Task ReloadAsync()
        {
            _text = System.Globalization.CultureInfo.CurrentUICulture.Name + "|reloaded";
            return Task.CompletedTask;
        }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, _text);
            builder.CloseElement();
        }
    }

    private sealed class Counter : LiveComponentBase
    {
        [Parameter]
        public Task? ReloadGate { get; set; }

        [Parameter]
        public bool FailOnReload { get; set; }

        public int Reads { get; private set; }

        protected override async Task OnInitializedAsync()
        {
            await LoadAsync();
            await ReloadOnAsync(LiveSignalKind.InboxChanged, LoadAsync);
        }

        private async Task LoadAsync()
        {
            if (Reads >= 1 && FailOnReload)
                throw new InvalidOperationException("the query failed");

            if (Reads >= 1 && ReloadGate is { } gate)
                await gate;

            Reads++;
        }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, $"reads={Reads}");
            builder.CloseElement();
        }
    }
}
