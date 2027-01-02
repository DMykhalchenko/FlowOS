// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13999 (boards SpacePublicBack, DeskSpacePublicBack) — the page of a space as the app draws it.
public sealed class SpacePageBodyTests : FlowOSTestContext
{
    private const string Host = "https://flowos.test";

    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahead = Now.AddHours(7);

    private readonly ISpacePageReader _pages = Substitute.For<ISpacePageReader>();
    private readonly ISpaceRequestSender _sender = Substitute.For<ISpaceRequestSender>();
    private readonly ILearningPlanOffersClient _plans = Substitute.For<ILearningPlanOffersClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly List<Guid> _booked = [];
    private int _left;

    public SpacePageBodyTests()
    {
        Services.AddSingleton(_pages);
        Services.AddSingleton(_sender);
        Services.AddSingleton(_plans);
        var clock = new FixedClock(Now);
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
    }

    private static SpacePage Page(string slug, bool? favorite = false) => new(
        new("Space " + slug, slug, "вул. Прикладна, 1", "Київ", null, null, [new(Guid.NewGuid(), "Hatha", Ahead, Ahead.AddHours(1), 10, 4)],
            [new(Guid.NewGuid(), "Олена", null, "/media/face.jpg", "olena")], [], LogoRef: "logo.webp", GalleryImages: ["/media/one.jpg"]),
        null, [], HasLearning: false, SeekOn: false, ProposeTo: [new(Guid.NewGuid(), "Олена")], null, null, favorite);

    private void Answers(SpacePage page) => _pages.ReadAsync(page.Home!.Slug, _actor, Arg.Any<CancellationToken>()).Returns(page);

    private IRenderedComponent<SpacePageBody> Draw(string slug, Func<Exception, bool>? failure = null, string? sheet = null, bool over = false) => Render<SpacePageBody>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.Slug, slug).Add(x => x.MediaHost, Host).Add(x => x.OnFailure, failure).Add(x => x.Sheet, sheet).Add(x => x.PanelOpen, over)
        .Add(x => x.OnBook, EventCallback.Factory.Create<Guid>(this, _booked.Add)).Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _left++)));

    [Fact]
    public void EveryPicture_IsTheSites()
    {
        Answers(Page("lotus"));

        var pictures = Draw("lotus").FindAll("img, image").Select(i => i.GetAttribute("src") ?? i.GetAttribute("href")!).ToList();

        Assert.Contains(pictures, p => p.Contains("/media/one.jpg", StringComparison.Ordinal));
        Assert.Contains(pictures, p => p.Contains("/media/logo.webp", StringComparison.Ordinal));
        Assert.Contains(pictures, p => p.Contains("/media/face.jpg", StringComparison.Ordinal));
        Assert.All(pictures, p => Assert.StartsWith(Host + "/media/", p, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARowOfTheSchedule_GivesTheClassToTheHost_InTheSheetAndInTheWideFrame()
    {
        var page = Page("lotus");
        Answers(page);
        var cut = Draw("lotus", sheet: "sched");
        var held = page.Home!.UpcomingSlots[0].Id;

        foreach (var row in new[] { "a.shs-chip", "a.shd-chip" })
            await cut.Find($"{row}[href$='{held}']").ClickAsync(new());

        Assert.Equal([held, held], _booked);
    }

    [Fact]
    public void TheSheetOfTheAddress_IsOpen_AndRestsUnderAClass()
    {
        Answers(Page("lotus"));

        var open = Draw("lotus", sheet: "sched");
        Assert.Equal("sched", open.Find(".shs-layer[data-open=true]").GetAttribute("data-sheet"));
        Assert.Empty(open.FindAll("[data-sheets-under]"));

        Assert.NotEmpty(Draw("lotus", sheet: "sched", over: true).FindAll("[data-sheets-under] .shs-layer[data-open=true]"));
    }

    // #14065 — the learning plans stand at the addresses of the page, and the host takes them away.
    [Theory]
    [InlineData("learning", null, "[data-testid=public-plans-list]", "/s/lotus")]
    [InlineData(null, "basics", "[data-testid=public-plan-start]", "/s/lotus?sheet=learning")]
    public async Task TheLearningPlans_AreSheetsOfThePage_ClosedByTheHost(string? sheet, string? plan, string drawn, string under)
    {
        Answers(Page("lotus"));
        _plans.GetAsync(PlanPageKind.Space, "lotus", _actor, Arg.Any<CancellationToken>()).Returns([new(Guid.NewGuid(), "basics", "Basics", PathForm.Steps, null, null, 0, null, 0, [])]);
        var closed = new List<string>();

        var cut = Render<SpacePageBody>(p => p
            .Add(x => x.ActorId, _actor.Value).Add(x => x.Slug, "lotus").Add(x => x.Sheet, sheet).Add(x => x.Plan, plan)
            .Add(x => x.OnPlansClose, EventCallback.Factory.Create<string>(this, closed.Add)));

        Assert.Contains("Space lotus", cut.Find(drawn + " .pp-sub").TextContent, StringComparison.Ordinal);
        await cut.InvokeAsync(() => cut.FindComponents<FlowSheet>().Single(s => s.Markup.Contains("pp-title", StringComparison.Ordinal)).Instance.OnClose.InvokeAsync());
        Assert.Equal([under], closed);
    }

    [Fact]
    public void ThePlans_AreNotRead_WhileNoneIsOpened()
    {
        Answers(Page("lotus"));
        Draw("lotus");

        Assert.Empty(_plans.ReceivedCalls());
    }

    [Fact]
    public async Task TheBackKey_IsAlwaysThere_AndBelongsToTheHost()
    {
        Answers(Page("lotus"));
        var cut = Draw("lotus");

        var back = cut.Find(".pub-hero-back");
        Assert.False(back.HasAttribute("hidden"));
        await back.ClickAsync(new());

        Assert.Equal(1, _left);
    }

    // #14074 (board SpacePropose) — a link of the site opens the same sheet, and it is there only for who has the space «В обраному».
    [Fact]
    public async Task TheRequestForAClass_OpensFromItsAddress_AndIsSentToTheTeacherOfThePage()
    {
        var page = Page("lotus", favorite: true) with { SeekOn = true };
        Answers(page);
        _sender.SendAsync(default!, default, default!, default).ReturnsForAnyArgs(true);

        var cut = Draw("lotus", sheet: "propose");
        Assert.Equal("propose", cut.Find(".shs-layer[data-open=true]").GetAttribute("data-sheet"));
        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.FindAll(".whc-day")[1].Click();
        cut.FindAll(".whc-part")[2].Click();
        await cut.Find(".srs-send").ClickAsync(new());

        await _sender.Received(1).SendAsync("lotus", _actor, Arg.Is<SpaceRequestDraft>(d => d.Whom == page.ProposeTo[0].Key && d.What == "Інь-йога"), Arg.Any<CancellationToken>());
        Assert.NotEmpty(cut.FindAll(".srs-done"));

        foreach (var none in new[] { Page("lily"), Page("rose", favorite: null), Page("iris", favorite: true) with { ProposeTo = [] } })
        {
            Answers(none);
            Assert.Empty(Draw(none.Home!.Slug, sheet: "propose").FindAll("[data-sheet=propose]"));
        }
    }

    [Fact]
    public async Task Favourite_IsOnePress_TheKeySaysWhatIsSoNow_AndTheOfferOfAClassComesWithIt()
    {
        Answers(Page("lotus"));
        _pages.SetFavoriteAsync(default!, default, default, default).ReturnsForAnyArgs(true);
        var cut = Draw("lotus");
        Assert.Equal("false", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));
        Assert.Empty(cut.FindAll("a[href='/s/lotus?sheet=propose']"));

        await cut.Find(".pub-hero-fav").ClickAsync(new());
        Assert.Equal("true", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));
        Assert.NotEmpty(cut.FindAll("a[href='/s/lotus?sheet=propose']"));
        await cut.Find(".pub-hero-fav").ClickAsync(new());
        Assert.Equal("false", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));

        await _pages.Received(1).SetFavoriteAsync("lotus", _actor, true, Arg.Any<CancellationToken>());
        await _pages.Received(1).SetFavoriteAsync("lotus", _actor, false, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFavouriteThatWasNotTaken_LeavesTheKeyAsItWas_AndSaysSo(bool gone)
    {
        Answers(Page("lotus"));
        if (gone)
            _pages.SetFavoriteAsync(default!, default, default, default).ReturnsForAnyArgs(false);
        else
            _pages.SetFavoriteAsync(default!, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        var cut = Draw("lotus");

        await cut.Find(".pub-hero-fav").ClickAsync(new());

        Assert.Equal("false", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));
        Assert.NotEmpty(cut.FindAll(".pub-hero-notice"));
    }

    [Fact]
    public void ToAHostOfTheSpace_NoFavouriteIsOffered()
    {
        Answers(Page("lotus", favorite: null));

        var cut = Draw("lotus");

        Assert.NotEmpty(cut.FindAll(".pub-hero-screen"));
        Assert.Empty(cut.FindAll(".pub-hero-fav"));
    }

    [Fact]
    public async Task ASwitchedOffSpace_SaysSo_AndLeadsBack()
    {
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs(new SpacePage(
            null, new("Лотос", "+380 44 000 00 00", null, null, null), [], HasLearning: false, SeekOn: false, ProposeTo: [], null, null, Favorite: null));

        var cut = Draw("lotus");

        Assert.Contains("+380 44 000 00 00", cut.Find(".sh-off").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll(".sh-off a[href='/me/teachers']"));
        Assert.Empty(cut.FindAll(".pub-hero-screen"));
        await cut.Find(".spb-back").ClickAsync(new());
        Assert.Equal(1, _left);
    }

    [Fact]
    public async Task AnAddressWithNoSpace_SaysSo_AndLeadsBack()
    {
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs((SpacePage?)null);

        var cut = Draw("nobody");

        Assert.NotEmpty(cut.FindAll(".spb-absent"));
        Assert.Empty(cut.FindAll(".pub-hero-screen"));
        await cut.Find(".spb-back").ClickAsync(new());
        Assert.Equal(1, _left);
    }

    [Fact]
    public async Task AFailure_OffersToReadAgain()
    {
        var page = Page("lotus");
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs(_ => throw new HttpRequestException("no network"), _ => page);
        var cut = Draw("lotus");
        Assert.Empty(cut.FindAll(".spb-absent"));

        await cut.FindAll(".spb button").Last().ClickAsync(new());

        Assert.NotEmpty(cut.FindAll(".pub-hero-screen"));
    }

    [Fact]
    public void AnEndedSession_IsTheHostsToAnswer()
    {
        var ended = new InvalidOperationException("signed out");
        _pages.ReadAsync(default!, default, default).ThrowsAsyncForAnyArgs(ended);
        Exception? told = null;

        var cut = Draw("lotus", e =>
        {
            told = e;
            return true;
        });

        Assert.Same(ended, told);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AnotherSpace_TakesThePlaceOfThisOne()
    {
        Answers(Page("lotus"));
        Answers(Page("syntez"));
        var cut = Draw("lotus");

        cut.Render(p => p.Add(x => x.Slug, "syntez"));

        Assert.Equal("Space syntez", cut.Find(".pub-name").TextContent.Trim());
    }
}
