// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14047 (boards SpaceClassesBack, SpaceClassesMonth, SpaceClassesFilter) — the full schedule of a space as the app draws it.
public sealed class SpaceClassesBodyTests : FlowOSTestContext
{
    private const string Host = "https://flowos.test";

    // A Monday.
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly PublicClassSlot Hatha = Class("Hatha", Now.AddHours(7), "Олена");
    private static readonly PublicClassSlot Yin = Class("Yin", Now.AddDays(1), "Марта");

    private readonly ISpaceClassesReader _classes = Substitute.For<ISpaceClassesReader>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly List<Guid> _booked = [];
    private int _left;

    public SpaceClassesBodyTests()
    {
        Services.AddSingleton(_classes);
        var clock = new FixedClock(Now);
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static PublicClassSlot Class(string title, DateTimeOffset at, string teacher, int booked = 4) =>
        new(Guid.NewGuid(), title, at, at.AddHours(1), 10, booked, PublicClassStatus.Open, 40_000, InstructorName: teacher, InstructorId: Guid.NewGuid());

    private static SpaceClasses Classes(params PublicClassSlot[] slots) => new("Lotus", slots, TrialClassPolicyResult.Disabled, new SpaceClassesHead(
        "вул. Прикладна, 1", "Київ", LogoRef: "logo.webp", Photo: "/media/one.jpg", GoogleBusinessProfileUrl: "https://maps.example/x", SubscribeHref: "https://flowos.test/ical/x.ics", SeekOn: true,
        MoreClasses: new ClassCatalogueLink("/classes/kyiv/yoga", "More yoga"), Guide: new ClassCatalogueLink("/guides/podil", "Podil")));

    private void Answers(SpaceClasses? classes) =>
        _classes.ReadAsync("lotus", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<bool>(), _actor, Arg.Any<CancellationToken>()).Returns(classes);

    private int Reads => _classes.ReceivedCalls().Count();

    private IRenderedComponent<SpaceClassesBody> Draw(Func<Exception, bool>? failure = null, string? view = null, string? month = null) => Render<SpaceClassesBody>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.Slug, "lotus").Add(x => x.MediaHost, Host).Add(x => x.OnFailure, failure).Add(x => x.ViewQuery, view).Add(x => x.MonthQuery, month)
        .Add(x => x.OnBook, EventCallback.Factory.Create<Guid>(this, _booked.Add)).Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _left++)));

    [Fact]
    public void EveryPicture_IsTheSites()
    {
        Answers(Classes(Hatha));

        var pictures = Draw().FindAll("img").Select(i => i.GetAttribute("src")!).ToList();

        Assert.Contains(pictures, p => p.Contains("/media/one.jpg", StringComparison.Ordinal));
        Assert.Contains(pictures, p => p.Contains("/media/logo.webp", StringComparison.Ordinal));
        Assert.All(pictures, p => Assert.StartsWith(Host + "/media/", p, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AClass_IsGivenToTheHost_FromTheListTheWeekAndTheMonth()
    {
        Answers(Classes(Hatha));

        await Draw().Find($".cls-view--agenda a[href$='{Hatha.Id}']").ClickAsync(new());
        await Draw().Find($".cls-month-panel a[href$='{Hatha.Id}']").ClickAsync(new());
        await Draw(view: "week").Find($".cls-view--week a[href$='{Hatha.Id}']").ClickAsync(new());

        Assert.Equal([Hatha.Id, Hatha.Id, Hatha.Id], _booked);
    }

    [Fact]
    public void WhatStandsUnderTheSchedule_IsDrawnFromTheAnswer_AndTheAddressIsALinkWhileThereIsNoMap()
    {
        Answers(Classes(Hatha));
        var cut = Draw();

        Assert.NotEmpty(cut.FindAll("a.cml-seek"));
        Assert.Equal(["/classes/kyiv/yoga", "/guides/podil"], cut.FindAll(".cml-quiet > a.cml").Select(a => a.GetAttribute("href")).Take(2));
        Assert.Equal("https://maps.example/x", cut.Find(".cml-quiet > a.cls-gmaps").GetAttribute("href"));
        Assert.Contains(cut.FindAll(".cml-quiet > a"), a => a.GetAttribute("href")!.EndsWith("/ical/x.ics", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("iframe"));
    }

    [Fact]
    public void AClassOpenOverTheSchedule_ReadsNothingAnew()
    {
        Answers(Classes(Hatha));
        var cut = Draw();
        var before = Reads;

        cut.Render(p => p.Add(x => x.PanelOpen, true));

        Assert.NotEmpty(cut.FindAll(".pub-desk--panel"));
        Assert.Equal(before, Reads);
    }

    [Fact]
    public async Task AfterABooking_ThePlacesAreCountedAnew_AndTheFilterAndTheDayStay()
    {
        Answers(Classes(Hatha, Yin));
        var cut = Draw();
        await PickTheFirstTeacherAsync(cut);
        var chosen = Rows(cut);
        Assert.Single(chosen);
        var day = cut.Find(".cls-month-cell--selected").GetAttribute("aria-label");

        Answers(Classes(Hatha with { BookedCount = 10 }, Yin with { BookedCount = 10 }));
        var before = cut.Find(".cls-view--agenda .pcr").TextContent;
        await cut.InvokeAsync(() => cut.Instance.ReloadAsync());

        Assert.Equal(chosen, Rows(cut));
        Assert.NotEqual(before, cut.Find(".cls-view--agenda .pcr").TextContent);
        Assert.NotNull(day);
        Assert.Single(cut.FindAll(".cls-month-cell--selected"));
    }

    [Fact]
    public async Task APeriodThatCouldNotBeRead_SaysSo_KeepsTheKeys_AndIsRepeated()
    {
        Answers(Classes(Hatha));
        var cut = Draw();
        _classes.ReadAsync("lotus", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<bool>(), _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));

        await cut.FindAll(".cls-view--month .cls-page-btn").Last().ClickAsync(new());

        Assert.NotEmpty(cut.FindAll(".cls-view--month .cls-page-btn"));
        Assert.Equal("Lotus", cut.Find(".pub-desk-name").TextContent.Trim());
        var retry = cut.Find(".cls-view--month .fer-retry");

        Answers(Classes(Class("February", Now.AddDays(30), "Олена")));
        await retry.ClickAsync(new());

        Assert.Empty(cut.FindAll(".fer"));
        Assert.NotEmpty(cut.FindAll(".cls-month-line"));
    }

    [Fact]
    public async Task AScheduleThatCouldNotBeRead_CanBeReadAgain_AndBeLeft()
    {
        _classes.ReadAsync("lotus", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<bool>(), _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));
        var cut = Draw();

        await cut.Find(".flow-round-key").ClickAsync(new());
        Assert.Equal(1, _left);

        Answers(Classes(Hatha));
        await cut.Find(".fer-retry").ClickAsync(new());

        Assert.Single(Rows(cut));
    }

    [Fact]
    public void AnEndedSession_IsTheHosts_AndNothingIsSaidAboutIt()
    {
        _classes.ReadAsync("lotus", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<bool>(), _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("ended"));
        var told = 0;

        var cut = Draw(failure: _ => ++told > 0);

        Assert.Equal(1, told);
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Fact]
    public async Task AnAddressWithNoSpace_SaysSo_AndCanBeLeft()
    {
        Answers(null);
        var cut = Draw();

        Assert.NotEmpty(cut.FindAll(".cls-not-found"));
        await cut.Find(".flow-round-key").ClickAsync(new());

        Assert.Equal(1, _left);
    }

    [Fact]
    public void AnEmptyMonth_IsTold()
    {
        Answers(Classes());

        Assert.NotEmpty(Draw().FindAll(".cls-view--month .cls-empty"));
    }

    [Fact]
    public void TheMonthOfALink_IsReadForItsOwnWindow()
    {
        Answers(Classes(Class("March", new DateTimeOffset(2027, 3, 10, 9, 0, 0, TimeSpan.Zero), "Олена")));

        Draw(view: "month", month: "2027-03");

        var windows = _classes.ReceivedCalls().Select(c => (From: (DateTimeOffset)c.GetArguments()[1]!, To: (DateTimeOffset)c.GetArguments()[2]!, Head: (bool)c.GetArguments()[3]!)).ToList();
        Assert.Equal(2, windows.Count);
        Assert.True(windows[0].Head);
        Assert.False(windows[1].Head);
        Assert.InRange(new DateTimeOffset(2027, 3, 31, 12, 0, 0, TimeSpan.Zero), windows[0].From, windows[0].To);
        Assert.All(windows, w => Assert.InRange((w.To - w.From).TotalDays, 1, ISpaceClassesReader.MaxDays));
    }

    private static List<string?> Rows(IRenderedComponent<SpaceClassesBody> cut) => [.. cut.FindAll(".cls-view--agenda a.pcr-chip").Select(a => a.GetAttribute("href"))];

    private static async Task PickTheFirstTeacherAsync(IRenderedComponent<SpaceClassesBody> cut)
    {
        await cut.Find(".cfc-chip").ClickAsync(new());
        await cut.FindAll(".cfc-values--narrow .cfc-value")[1].ClickAsync(new());
    }
}
