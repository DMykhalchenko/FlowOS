// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Offline;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11319 / ADR-0031 (board ActualOfferSnapshot, D52-X19): the one-time offer of an installed PWA, a row of THIS device in «Потребує дії» — one action, no «Не зараз».
// Whether the PWA is installed and whether the 30 days ran are the script's (OfflineSnapshotTests); here the row is drawn from what the store says and the tap turns the switch on.
public sealed class OfflineOfferRowTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("4289f097-0ea5-4d43-9d79-863b8c740e73");

    private sealed class RecordingStore(bool offer) : IOfflineSnapshotStore
    {
        public List<(Guid Actor, bool On)> Switched { get; } = [];

        public ValueTask<bool> IsEnabledAsync(Guid actorId) => ValueTask.FromResult(false);

        public ValueTask<bool> OfferShownAsync(Guid actorId) => ValueTask.FromResult(offer);

        public ValueTask SetEnabledAsync(Guid actorId, bool on)
        {
            Switched.Add((actorId, on));
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> WriteAsync(Guid actorId, string scope, IReadOnlyList<OfflineSnapshotEntry> entries, DateTimeOffset sessionEndsAtUtc) => ValueTask.FromResult(false);

        public ValueTask SyncAsync(Guid actorId, string scope) => ValueTask.CompletedTask;

        public ValueTask ClearSnapshotAsync() => ValueTask.CompletedTask;

        public ValueTask<SavedSchedule?> ReadAsync(string language) => ValueTask.FromResult<SavedSchedule?>(null);

        public ValueTask ClearAllAsync() => ValueTask.CompletedTask;
    }

    private IRenderedComponent<NeedsActionBlock> Render(RecordingStore store, bool flagOn, Guid? actor)
    {
        JSInterop.Setup<string>("flowosPushState").SetResult("unsupported");
        JSInterop.Setup<bool>("flowosPushTodoHidden").SetResult(true);
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(Arg.Any<ReleaseFlag>()).Returns(flagOn);
        Services.AddSingleton(flags);
        Services.AddScoped<IOfflineSnapshotStore>(_ => store);
        return Render<NeedsActionBlock>(p =>
        {
            p.Add(x => x.Rows, []);
            if (actor is { } a)
                p.Add(x => x.ActorId, a);
        });
    }

    [Fact]
    public void WhenTheStoreOffersIt_TheRowIsOneActionInPlaceOfTheEmptyLine_AndHasNoNotNow()
    {
        var cut = Render(new RecordingStore(offer: true), flagOn: true, Actor);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=offline-offer-row]")));
        Assert.Equal("1", cut.Find(".na-count").TextContent.Trim());
        Assert.Equal("Schedule without internet", cut.Find("[data-testid=offline-offer-row] .na-name").TextContent.Trim());
        Assert.Equal("Turn on", cut.Find("[data-testid=offline-offer-row] .na-pill").TextContent.Trim());
        Assert.Single(cut.FindAll("[data-testid=offline-offer-row] button"));
        Assert.DoesNotContain("Not now", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ATap_SwitchesTheSnapshotOnForThatPerson_AndTheRowIsGone()
    {
        var store = new RecordingStore(offer: true);
        var cut = Render(store, flagOn: true, Actor);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=offline-offer-row]")));

        cut.Find("[data-testid=offline-offer-row] button").Click();

        Assert.Equal([(Actor, true)], store.Switched);
        Assert.Empty(cut.FindAll("[data-testid=offline-offer-row]"));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void WithTheFlagOffOrNoPerson_ThereIsNoRow_AndNothingIsAsked(bool flagOn, bool hasActor)
    {
        var cut = Render(new RecordingStore(offer: true), flagOn, hasActor ? Actor : null);

        cut.WaitForAssertion(() => Assert.Contains("All important things are done", cut.Find(".na-empty").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=offline-offer-row]"));
    }

    [Fact]
    public void WhenTheStoreDoesNotOfferIt_ThereIsNoRow()
    {
        var cut = Render(new RecordingStore(offer: false), flagOn: true, Actor);

        cut.WaitForAssertion(() => Assert.Contains("All important things are done", cut.Find(".na-empty").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=offline-offer-row]"));
    }
}
