// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.WhatsNew;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13970 (board WhatsNew) — «Що нового» as the app draws it.
public sealed class MyWhatsNewBodyTests : FlowOSTestContext
{
    private static readonly MyWhatsNew News = new(
        [
            new("2026-W41", new(2026, 10, 5), new(2026, 10, 11), [new(ChangelogAudience.Client, "Для учня", 1), new(ChangelogAudience.Studio, "Для хоста", 2)]),
            new("2026-W40", new(2026, 9, 28), new(2026, 10, 4), [new(ChangelogAudience.Client, "Давніше", 3)]),
        ],
        [], [ChangelogAudience.Client], new(2026, 10, 5));

    private readonly IMyWhatsNewClient _client = Substitute.For<IMyWhatsNewClient>();
    private readonly Guid _actor = Guid.NewGuid();

    public MyWhatsNewBodyTests() => Services.AddSingleton(_client);

    private PlatformActorId Actor => new(_actor);

    private void Answers(MyWhatsNew news) => _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(news);

    private IRenderedComponent<MyWhatsNewBody> Draw(Func<Exception, bool>? failure = null) =>
        Render<MyWhatsNewBody>(p => p.Add(x => x.ActorId, _actor).Add(x => x.OnFailure, failure));

    private static string[] Rows(IRenderedComponent<MyWhatsNewBody> cut) => [.. cut.FindAll(".wn-line").Select(r => r.TextContent)];

    private static string?[] Dots(IRenderedComponent<MyWhatsNewBody> cut) => [.. cut.FindAll(".wn-dot").Select(d => d.GetAttribute("data-new"))];

    [Fact]
    public void WhatIsForThePerson_IsDrawn_WithTheDotOnWhatCameOutSinceTheLastVisit()
    {
        Answers(News);

        var cut = Draw();

        Assert.Equal(["Для учня", "Давніше"], Rows(cut));
        Assert.Equal(["true", "false"], Dots(cut));
        Received.InOrder(() =>
        {
            _client.GetAsync(Actor, Arg.Any<CancellationToken>());
            _client.MarkViewedAsync(Actor, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public void Everything_IsOneTabAway()
    {
        Answers(News);
        var cut = Draw();

        cut.FindAll(".wn-tab")[1].Click();

        Assert.EndsWith("?for=all", Services.GetRequiredService<NavigationManager>().Uri);
        cut.WaitForAssertion(() => Assert.Equal(["Для учня", "Для хоста", "Давніше"], Rows(cut)));
    }

    [Fact]
    public void WhileItIsRead_ThePageSaysSo_AndNotThatThereIsNothing()
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(new TaskCompletionSource<MyWhatsNew>().Task);

        var cut = Draw();

        Assert.Single(cut.FindAll("[aria-busy=true]"));
        Assert.Empty(cut.FindAll(".wn-state"));
    }

    [Fact]
    public void AFailedRead_CanBeRepeated_AndMarksNoVisit()
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = Draw();
        Assert.Empty(cut.FindAll(".wn-state"));
        _client.DidNotReceiveWithAnyArgs().MarkViewedAsync(default!, default);

        Answers(News);
        cut.FindComponent<FlowErrorState>().Find("button").Click();

        Assert.Equal(["Для учня", "Давніше"], Rows(cut));
        Assert.Empty(cut.FindComponents<FlowErrorState>());
    }

    [Fact]
    public void AVisitThatWasNotMarked_CostsNobodyThePage()
    {
        Answers(News);
        _client.MarkViewedAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));

        Assert.Equal(["Для учня", "Давніше"], Rows(Draw()));
    }

    [Fact]
    public void AWeekReadAgain_KeepsTheDotsOfThisVisit()
    {
        Answers(News with { FailedWindows = ["2026-W42"] });
        var cut = Draw();

        // The server has this visit by now.
        Answers(News with { ViewedOn = new(2026, 12, 31) });
        cut.Find(".wn-err button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".wn-err")));
        Assert.Equal(["true", "false"], Dots(cut));
    }

    [Fact]
    public void AnEndedSession_IsTheHostsToAnswer()
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("401"));

        Assert.Empty(Draw(_ => true).FindComponents<FlowErrorState>());
    }
}
