// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Help;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Help;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #14041 — the help of the app: the site's own articles, read over the API, in the site's views.
public sealed class HelpReaderTests : FlowOSTestContext
{
    private const string Site = "https://flowos.test";

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly EmbeddedHelpCatalogue _published = new(typeof(EmbeddedHelpCatalogue).Assembly);
    private readonly IHelpLibraryClient _client = Substitute.For<IHelpLibraryClient>();
    private readonly Clock _clock = new();
    private readonly ReadHelpCatalogue _read;

    public HelpReaderTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(HelpLibrary.Of(_published, new OneShot(), classCatalogue: true));
        _read = new ReadHelpCatalogue(_client, Site, _clock);
        Services.AddSingleton<IHelpCatalogue>(_read);
        Services.AddSingleton<IHelpShotCatalogue>(_read);
        Services.AddSingleton<IClassCatalogueLinks>(_read);
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private HelpLibrary Corrected()
    {
        var library = HelpLibrary.Of(_published, new OneShot(), true);
        return library with { Articles = [.. library.Articles.Select(a => a.Slug == "create-series" ? a with { Title = "Виправлена стаття про серію" } : a)] };
    }

    private sealed class OneShot : IHelpShotCatalogue
    {
        public string? Window => null;

        public IReadOnlyList<HelpShot> For(string slug, int step) =>
            step == 1 ? [new(slug, 1, 390, "dark", slug + "/1-390-dark.jpg", 780, 600, new(10, 20, 30, 40), "abc")] : [];
    }

    [Fact]
    public async Task WhatIsRead_AnswersAsTheSitesOwnCatalogue()
    {
        await _read.ReadAsync();

        Assert.NotEmpty(_published.All);
        Assert.Equal(_published.All.Select(a => a.Slug), _read.All.Select(a => a.Slug));
        foreach (var role in Enum.GetValues<HelpRole>())
            Assert.Equal(_published.OfRole(role).Select(a => a.Slug), _read.OfRole(role).Select(a => a.Slug));
        Assert.Equal(_published.Search("серію").Select(a => a.Slug), _read.Search("серію").Select(a => a.Slug));
        foreach (var page in _published.All.Select(a => a.Route).Append("/no/such/page"))
            Assert.Equal(_published.ForRoute(page)?.Slug, _read.ForRoute(page)?.Slug);
        Assert.Null(_read.Find("no-such-article"));
    }

    // Selectors, actions and states are for the capture run; the flag says what is not out yet.
    [Fact]
    public async Task WhatOnlyTheCaptureRunNeeds_IsNotSent()
    {
        var sent = System.Text.Json.JsonSerializer.Serialize(HelpLibrary.Of(_published, new OneShot(), true), FlowOS.Web.FirstParty.FirstPartyJson.Options);
        Assert.Contains(_published.All.SelectMany(a => a.Steps), s => s.Selector.Length > 0);

        Assert.All(["\"selector\"", "\"at\"", "\"do\"", "\"state\"", "\"overlays\"", "\"flag\"", "\"commit\""], name => Assert.DoesNotContain(name, sent, StringComparison.Ordinal));
        await _read.ReadAsync();
        Assert.All(_read.All.SelectMany(a => a.Steps), s => Assert.Empty(s.Selector));
    }

    [Fact]
    public async Task AskedTwiceAtOnce_ReadsOnce_AndAFailedReadIsTriedAgain()
    {
        var answer = new TaskCompletionSource<HelpLibrary>();
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(_ => answer.Task, _ => Task.FromResult(HelpLibrary.Of(_published, new OneShot(), true)));
        var changed = 0;
        _read.Changed += () => changed++;

        var both = new[] { _read.ReadAsync(), _read.ReadAsync() };
        answer.SetException(new HttpRequestException("down"));
        foreach (var one in both)
            await Assert.ThrowsAsync<HttpRequestException>(() => one);
        Assert.False(_read.IsRead);
        Assert.Equal(0, changed);

        await _read.ReadAsync();
        await _read.ReadAsync();

        Assert.True(_read.IsRead);
        Assert.Equal(1, changed);
        Assert.Equal(2, _client.ReceivedCalls().Count());
    }

    // #14058 — an app stays open for days, and the site corrects an article meanwhile.
    [Theory]
    [InlineData(359, 1)]
    [InlineData(360, 2)]
    [InlineData(-360, 2)]
    public async Task AskedLater_ItIsReadAgainOnlyWhenItIsOld(int minutes, int reads)
    {
        await _read.ReadAsync();
        _clock.Now += TimeSpan.FromMinutes(minutes);

        await _read.ReadAsync();
        await _read.ReadAsync();

        Assert.Equal(reads, _client.ReceivedCalls().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("create-series")]
    public async Task AnOldArticle_StaysWhileItIsReadAgain_AndTheCorrectedOneComesByItself(string? slug)
    {
        await _read.ReadAsync();
        _clock.Now += ReadHelpCatalogue.Fresh;
        var answer = new TaskCompletionSource<HelpLibrary>();
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(_ => answer.Task);

        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, slug));
        if (slug is null)
            cut.Find("input.hf-search").Input("серію");

        Assert.Empty(cut.FindAll("[aria-busy='true']"));
        Assert.DoesNotContain("Виправлена стаття про серію", cut.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll(slug is null ? "a.hf-link[href='/help/create-series']" : "h1.hv-title"));

        answer.SetResult(Corrected());

        cut.WaitForAssertion(() => Assert.Contains("Виправлена стаття про серію", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnOldArticle_StaysWhenTheReadFails_AndTheNextOneOpenedAsksAgain()
    {
        await _read.ReadAsync();
        _clock.Now += ReadHelpCatalogue.Fresh;
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Task.FromResult(Corrected()));

        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, "book-a-class"));

        Assert.NotEmpty(cut.FindAll("h1.hv-title"));
        Assert.Empty(cut.FindAll(".fer"));

        cut.Render(p => p.Add(x => x.Slug, "create-series"));
        cut.WaitForAssertion(() => Assert.Equal("Виправлена стаття про серію", cut.Find("h1.hv-title").TextContent.Trim()));
    }

    [Fact]
    public async Task AnOpenSheet_IsDrawnAnewWhenItIsTold()
    {
        await _read.ReadAsync();
        var state = Services.GetRequiredService<HelpSheetState>();
        var sheet = Render<HelpSheet>();
        state.Open("create-series");
        _clock.Now += ReadHelpCatalogue.Fresh;
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(Corrected());

        await _read.ReadAsync();
        state.Redraw();

        sheet.WaitForAssertion(() => Assert.Contains("Виправлена стаття про серію", sheet.Markup, StringComparison.Ordinal));
        Assert.Equal("create-series", state.OpenSlug);
    }

    // The person looks at the page's article or at what the search found while the newer articles come.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOpenChoice_IsDrawnAnew_AndKeepsWhatWasTyped(bool searching)
    {
        await _read.ReadAsync();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/calendar");
        var title = Assert.IsType<HelpArticle>(_read.ForRoute("/calendar")).Title;
        var state = Services.GetRequiredService<HelpSheetState>();
        var sheet = Render<HelpSheet>();
        state.OpenChoice();
        if (searching)
            sheet.Find(".hcp-search input").Input(title);
        sheet.WaitForAssertion(() => Assert.Contains(sheet.FindAll(".hcp-row-title"), t => t.TextContent.Trim() == title));
        var library = HelpLibrary.Of(_published, new OneShot(), true);
        _clock.Now += ReadHelpCatalogue.Fresh;
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(library with { Articles = [.. library.Articles.Select(a => a with { Title = "Виправлено: " + a.Title })] });

        await _read.ReadAsync();
        state.Redraw();

        sheet.WaitForAssertion(() => Assert.Contains(sheet.FindAll(".hcp-row-title"), t => t.TextContent.Trim() == "Виправлено: " + title));
        Assert.Equal(searching, sheet.FindAll(".hcp-row--page").Count == 0);
    }

    [Fact]
    public void TheList_IsTheSites_AndItsBackIsTheHosts()
    {
        var left = 0;
        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.OnLeave, () => left++));

        Assert.Equal("Довідка", cut.Find("h1.hi-title").TextContent.Trim());
        Assert.Contains(" " + _published.All.Count + " ", cut.Find(".hi-facts").TextContent, StringComparison.Ordinal);
        cut.Find("input.hf-search").Input("серію");
        Assert.NotEmpty(cut.FindAll("a.hf-link[href='/help/create-series']"));
        cut.Find("a.hi-back").Click();
        Assert.Equal(1, left);
    }

    [Fact]
    public void AnArticle_TakesItsPicturesFromTheSite_AndItsBackIsTheHosts()
    {
        var back = 0;
        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, "create-series").Add(x => x.OnList, () => back++));

        Assert.Equal("Як створити серію занять", cut.Find("h1.hv-title").TextContent.Trim());
        Assert.Equal(Site + "/help/shots/create-series/1-390-dark.jpg", cut.Find(".hp-shot img").GetAttribute("src"));
        cut.Find("a.hf-back").Click();
        Assert.Equal(1, back);
    }

    [Fact]
    public void TheArticleAboutBooking_LeadsToTheClassCatalogue() =>
        Assert.Equal("/classes", Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, "book-a-class")).Find("a.chl").GetAttribute("href"));

    [Fact]
    public void AnUnknownArticle_IsToldAsOnTheSite()
    {
        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, "no-such-article"));

        Assert.Equal("Такої статті немає", cut.Find("h1.hp-missing-title").TextContent.Trim());
        Assert.Equal("/help", cut.Find("a.hp-missing-link").GetAttribute("href"));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void TheAnswer_GoesToTheServer_AndStaysWhenThePageIsDrawnAgain(int key, bool helpful)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<HelpReader>(c => c.Add(x => x.Catalogue, _read).Add(x => x.Slug, "create-series")));

        cut.FindAll("button.hv-vote-key")[key].Click();

        _client.Received(1).VoteAsync("create-series", helpful, Arg.Any<CancellationToken>());
        cut.FindComponent<HelpReader>().Render(p => p.Add(x => x.Slug, "create-series"));
        Assert.NotEmpty(cut.FindAll(".hv-thanks"));
        Assert.Equal(!helpful, cut.FindAll(".hv-ask-key").Any(a => a.GetAttribute("href")!.StartsWith("/me/feedback?screen=", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnAnswerThatDidNotArrive_IsNotTheReadersTrouble()
    {
        _client.VoteAsync(default!, default, default).ReturnsForAnyArgs(_ => throw new HttpRequestException("down"));
        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, "create-series"));

        cut.FindAll("button.hv-vote-key")[0].Click();

        Assert.NotEmpty(cut.FindAll(".hv-thanks"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("create-series")]
    public void WhileItIsRead_TheWayBackIsThere_AndAFailureIsToldAndTriedAgain(string? slug)
    {
        var answer = new TaskCompletionSource<HelpLibrary>();
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(_ => answer.Task, _ => Task.FromResult(HelpLibrary.Of(_published, new OneShot(), true)));
        var cut = Render<HelpReader>(p => p.Add(x => x.Catalogue, _read).Add(x => x.Slug, slug));

        Assert.NotEmpty(cut.FindAll("[aria-busy='true']"));
        Assert.NotEmpty(cut.FindAll(slug is null ? "a.hi-back" : "a.hf-back"));
        Assert.Empty(cut.FindAll(".hp-missing, .hf-empty"));

        answer.SetException(new HttpRequestException("down"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));
        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(slug is null ? "a.hf-link" : "h1.hv-title")));
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Fact]
    public void AFailureTheHostAnswersItself_IsNotToldOnThePage()
    {
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns<HelpLibrary>(_ => throw new HttpRequestException("ended"));
        Exception? told = null;
        ScreenFailure host = e => { told = e; return true; };

        var cut = Render<CascadingValue<ScreenFailure>>(p => p.Add(x => x.Value, host).AddChildContent<HelpReader>(c => c.Add(x => x.Catalogue, _read)));

        Assert.IsType<HttpRequestException>(told);
        Assert.Empty(cut.FindAll(".fer"));
    }

    // The head of the app draws the key anew once the articles are here.
    [Fact]
    public async Task TheKey_HasNoArticleBeforeTheRead_AndOpensTheSheetAfterIt()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(_published.Find("create-series")!.Route);
        Assert.Empty(Render<FlowHelpKey>().FindAll("button"));

        await _read.ReadAsync();
        var key = Render<FlowHelpKey>();
        var sheet = Render<HelpSheet>();
        key.Find("button.fhk").Click();

        Assert.NotEmpty(sheet.FindAll(".hsh-full"));
        Assert.StartsWith(Site, sheet.Find(".hp-shot img").GetAttribute("src"), StringComparison.Ordinal);
    }
}
