// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13964 (boards Privacy, PrivacyExportPreparing, PrivacyExportReady, PrivacyCorrection, PrivacyCorrectionSent) — «Приватність» as the app draws it.
public sealed class MyPrivacyBodyTests : FlowOSTestContext
{
    private const string Pending = "privacy.request_already_pending";
    private static readonly DateTimeOffset Day = new(2026, 12, 11, 23, 30, 0, TimeSpan.Zero);
    private static readonly MyPrivacy Nothing = new(null, null, false, null);
    private static readonly MyPrivacy Preparing = Nothing with { Copy = new(MyPrivacyRequestState.Open, Day) };

    private readonly IMyPrivacyClient _client = Substitute.For<IMyPrivacyClient>();
    private readonly Guid _actor = Guid.NewGuid();
    private readonly List<bool> _sheet = [];
    private int _sentToTheWeb;

    public MyPrivacyBodyTests() => Services.AddSingleton(_client);

    private PlatformActorId Actor => new(_actor);

    private IRenderedComponent<MyPrivacyBody> Draw(MyPrivacy privacy, Func<Exception, bool>? failure = null)
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(privacy);
        return Render<MyPrivacyBody>(p => p.Add(x => x.ActorId, _actor).Add(x => x.TimeZoneId, "Europe/Kyiv")
            .Add(x => x.OnWeb, () => _sentToTheWeb++).Add(x => x.OnSheet, open => _sheet.Add(open)).Add(x => x.OnFailure, failure));
    }

    private static string[] Rows(IRenderedComponent<MyPrivacyBody> cut) =>
        [.. cut.FindAll(".prv-item").Select(r => $"{(r.LocalName == "button" ? "key" : "fact")} | {r.QuerySelector(".k")!.TextContent.Trim()} | {r.QuerySelector(".v")!.TextContent.Trim()} | {(r.QuerySelector(".prv-chev") ?? r.QuerySelector(".prv-act"))?.TextContent.Trim()}")];

    private static void ConfirmTheCopy(IRenderedComponent<MyPrivacyBody> cut)
    {
        cut.Find(".prv-item--export").Click();
        cut.FindAll(".prv-confirm button")[^1].Click();
    }

    private static IRenderedComponent<MyPrivacyBody> Write(IRenderedComponent<MyPrivacyBody> cut, string text)
    {
        cut.Find(".prv-item--correction").Click();
        cut.Find("textarea").Input(text);
        cut.Find("[data-testid=privacy-correction-send]").Click();
        return cut;
    }

    [Fact]
    public void WithNothingAskedFor_EveryRowIsAKey() => Assert.Equal(
        [
            "key | Cookies | Choose which cookies we may use. | ›",
            "key | Download a copy of my data | we'll put a file together, and it will be here | ›",
            "key | Correct my data | something is recorded wrongly — tell us | ›",
            "key | Delete my account | classes, bookings and messages will be deleted | ›",
        ],
        Rows(Draw(Nothing)));

    [Fact]
    public void WhatIsAskedForAlready_IsAFactWithNothingToPress()
    {
        var rows = Rows(Draw(new(Preparing.Copy, Day, true, new(MyPrivacyRequestState.Open, Day))));

        Assert.Equal("fact | Download a copy of my data | preparing the file | ", rows[1]);
        Assert.StartsWith("fact | Correct my data | ", rows[2], StringComparison.Ordinal);
        Assert.StartsWith("fact | Delete my account | ", rows[3], StringComparison.Ordinal);
    }

    // 11 December, 23:30 UTC is the 12th for a person in Kyiv.
    [Fact]
    public void AReadyFile_SaysTheLastDayOfThePersonsClock_AndIsTakenOnTheWeb()
    {
        var cut = Draw(Nothing with { Copy = new(MyPrivacyRequestState.Completed, Day), CopyReadyUntil = Day });

        Assert.Equal("key | Download a copy of my data | ready until 12 December | Download", Rows(cut)[1]);
        cut.Find(".prv-item--export").Click();
        Assert.Equal(1, _sentToTheWeb);
        Assert.Empty(cut.FindAll(".prv-confirm"));
    }

    [Fact]
    public void AnAnsweredRequest_NamesItsDay_AndCanBeAskedForAgain()
    {
        var rows = Rows(Draw(Nothing with { Copy = new(MyPrivacyRequestState.Completed, Day), Deletion = new(MyPrivacyRequestState.Rejected, Day) }));

        Assert.Contains("12 December 2026", rows[1], StringComparison.Ordinal);
        Assert.Contains("12 December 2026", rows[3], StringComparison.Ordinal);
        Assert.All(rows, r => Assert.StartsWith("key", r, StringComparison.Ordinal));
    }

    [Fact]
    public void TheCookiesAndTheDeletion_AreTheWebs()
    {
        var cut = Draw(Nothing);

        cut.Find(".prv-item--cookie").Click();
        cut.Find(".prv-item--danger").Click();

        Assert.Equal(2, _sentToTheWeb);
        Assert.Empty(cut.FindAll(".prv-confirm"));
    }

    [Fact]
    public void ACopy_IsAskedForOnlyAfterTheConfirmation_AndTheRowSaysItIsBeingPrepared()
    {
        _client.RequestCopyAsync(Actor, Arg.Any<CancellationToken>()).Returns(Preparing);
        var cut = Draw(Nothing);

        cut.Find(".prv-item--export").Click();
        cut.FindAll(".prv-confirm button")[0].Click();
        Assert.Empty(cut.FindAll(".prv-confirm"));
        _client.DidNotReceiveWithAnyArgs().RequestCopyAsync(default, default);

        ConfirmTheCopy(cut);
        Assert.Equal("fact | Download a copy of my data | preparing the file | ", Rows(cut)[1]);
        Assert.Empty(cut.FindAll(".prv-confirm"));
    }

    // The answer to the first request was lost on the way: the second one is refused, and the row then tells the truth.
    [Fact]
    public void ACopyAskedForAlready_IsSaid_AndTheRowIsReadAgain()
    {
        _client.RequestCopyAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException(Pending));
        var cut = Draw(Nothing);
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(Preparing);

        ConfirmTheCopy(cut);

        Assert.StartsWith("fact", Rows(cut)[1], StringComparison.Ordinal);
        Assert.Contains("already", cut.Find("[role=alert]").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ACopyThatCouldNotBeAskedFor_SaysSo_AndKeepsTheConfirmation()
    {
        _client.RequestCopyAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = Draw(Nothing);

        ConfirmTheCopy(cut);

        Assert.NotEmpty(cut.Find("[role=alert]").TextContent.Trim());
        Assert.False(cut.FindAll(".prv-confirm button")[^1].HasAttribute("disabled"));
    }

    [Fact]
    public void ACorrection_IsSent_OffersItsConversation_AndLeavesTheRowAFact()
    {
        var conversation = Guid.NewGuid();
        _client.CorrectAsync(Actor, "Absent on 3 December", Arg.Any<CancellationToken>()).Returns(new MyPrivacyCorrection(conversation));

        var cut = Write(Draw(Nothing), "  Absent on 3 December ");

        cut.WaitForAssertion(() => Assert.Equal($"/me/messages/c/{conversation}", cut.Find("[data-testid=privacy-correction-open]").GetAttribute("href")));
        Assert.StartsWith("fact", Rows(cut)[2], StringComparison.Ordinal);
        Assert.Equal([true], _sheet);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACorrectionThatDidNotGo_SaysSo_AndKeepsTheText(bool refused)
    {
        _client.CorrectAsync(Actor, Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(refused ? new InvalidOperationException(Pending) : new TaskCanceledException("timeout"));

        var cut = Write(Draw(Nothing), "Absent on 3 December");

        Assert.NotEmpty(cut.Find("[role=alert]").TextContent.Trim());
        Assert.Equal("Absent on 3 December", cut.Find("textarea").GetAttribute("value"));
        Assert.Empty(cut.FindAll("[data-testid=privacy-correction-open]"));
    }

    [Fact]
    public void AFailedRead_OffersToTryAgain_AndAFailureOfTheHostIsNotSaidTwice()
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = Render<MyPrivacyBody>(p => p.Add(x => x.ActorId, _actor).Add(x => x.TimeZoneId, "Europe/Kyiv"));
        Assert.Single(cut.FindComponents<FlowOS.Web.Components.Shared.FlowErrorState>());

        _client.CorrectAsync(Actor, Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("signed out"));
        Assert.Empty(Write(Draw(Nothing, _ => true), "Words").FindAll("[role=alert]"));
    }

    // Back from the web: what is asked for there shows; a sheet with a text in it is left alone.
    [Fact]
    public async Task ReadAgain_ShowsWhatChanged_ButNotUnderAnOpenSheet()
    {
        var cut = Draw(Nothing);
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(Nothing with { Deletion = new(MyPrivacyRequestState.Open, Day) });

        cut.Find(".prv-item--correction").Click();
        await cut.Instance.ReloadAsync();
        Assert.StartsWith("key", Rows(cut)[3], StringComparison.Ordinal);

        await cut.InvokeAsync(() => cut.FindComponent<PrivacyCorrectionSheet>().Instance.OnClose.InvokeAsync());
        await cut.Instance.ReloadAsync();
        Assert.StartsWith("fact", Rows(cut)[3], StringComparison.Ordinal);
        Assert.Equal([true, false], _sheet);
    }
}
