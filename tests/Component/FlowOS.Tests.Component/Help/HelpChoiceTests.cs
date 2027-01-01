using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Help;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #13702 (D52-K25, DEC-453) — boards WaiterKey, WaiterMenu, WaiterMenuArticle, WaiterMenuCalm, WaiterMenuNew, WaiterMenuHelp; canon: docs/ui/pages/help/spec.md.
public sealed class HelpChoiceTests : FlowOSTestContext
{
    private static readonly PlatformActorId Person = PlatformActorId.From(Guid.NewGuid());
    private static readonly HelpClass Again = new(Guid.NewGuid(), "Йога для спини", new DateTimeOffset(2099, 10, 14, 15, 0, 0, TimeSpan.Zero));
    private static readonly HelpClass Next = new(Guid.NewGuid(), "Гітара", new DateTimeOffset(2099, 10, 15, 7, 0, 0, TimeSpan.Zero));

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly HelpSheetState _state = new();
    private readonly FakeClient _client = new();

    public HelpChoiceTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.HelpChoice));
        Services.AddSingleton<IHelpChoiceClient>(_client);
        Services.AddSingleton(_state);
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    [Theory]
    [InlineData("/calendar")]
    [InlineData("/me/feed")]
    public void Key_IsTheMarkOnEveryPage_AndOpensTheChoiceNotTheArticle(string path)
    {
        At(path);
        var cut = Draw<FlowHelpKey>();

        var key = cut.Find("button.fhk");
        Assert.Equal("Допомога", key.GetAttribute("aria-label"));
        Assert.Equal("dialog", key.GetAttribute("aria-haspopup"));
        Assert.Equal("false", key.GetAttribute("aria-expanded"));
        Assert.Single(key.QuerySelectorAll("svg.fwk"));
        Assert.Empty(cut.FindAll(".fhk-q"));

        key.Click();
        Assert.True(_state.ChoiceOpen);
        Assert.Null(_state.OpenSlug);
        Assert.Equal("true", cut.Find("button.fhk").GetAttribute("aria-expanded"));

        cut.Find("button.fhk").Click();
        Assert.False(_state.IsOpen);
    }

    [Fact]
    public void HeadKey_CarriesTheCaption()
    {
        At("/me/feed");
        var cut = Draw<FlowHelpKey>(b => b.AddAttribute(1, nameof(FlowHelpKey.Head), true));

        Assert.Equal("Допомога", cut.Find(".fhk-head .fhk-caption").TextContent);
    }

    [Fact]
    public void TheNewPlacesDrawNothingWhileTheFlagIsOff()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate());
        At("/calendar");

        var cut = Draw<FlowHelpKey>(b =>
        {
            b.AddAttribute(1, nameof(FlowHelpKey.Head), true);
            b.AddAttribute(2, nameof(FlowHelpKey.MarkOnly), true);
        });

        Assert.Empty(cut.FindAll("button"));
        Assert.Equal(0, _client.Reads);
    }

    [Fact]
    public void TheFaceIsShownOnlyWhenTheClassesOfThePersonAllowIt()
    {
        var calm = Draw<FlowHelpKey>();
        calm.WaitForAssertion(() => Assert.Equal(1, _client.Reads));
        Assert.Empty(calm.FindAll(".fwk-body"));

        _client.Answer = _client.Answer with { Playful = true };
        var playful = Draw<HelpSheet>();
        _state.OpenChoice();
        playful.WaitForAssertion(() => Assert.Single(playful.FindAll(".hcp-mark .fwk-body")));
        calm.WaitForAssertion(() => Assert.Single(calm.FindAll(".fwk-body")));
    }

    [Fact]
    public void Choice_OfAPersonWithASensitiveClass_HasTheMarkWithoutTheFace()
    {
        _client.Answer = new HelpChoice(null, Next, HasClasses: true, Playful: false);
        var cut = Open("/calendar");

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a.hcp-action").Count));
        Assert.Single(cut.FindAll(".hcp-mark svg"));
        Assert.Empty(cut.FindAll(".fwk-body"));
    }

    [Fact]
    public void Choice_ShowsTheThreeActionsOfThePerson_EachALinkToWhatExists()
    {
        _client.Answer = new HelpChoice(Again, Next, HasClasses: true, Playful: true);
        var cut = Open("/calendar");

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("a.hcp-action").Count));
        Assert.Equal(["Записатися знову", "Моє наступне заняття", "Знайти інше заняття"], cut.FindAll(".hcp-action-title").Select(e => e.TextContent));
        Assert.Equal([$"/me/event/{Again.SlotId}", $"/me/event/{Next.SlotId}", "/classes"], cut.FindAll("a.hcp-action").Select(e => e.GetAttribute("href")));
        Assert.Equal("Йога для спини", cut.Find(".hcp-action-what").TextContent);
        Assert.StartsWith("\u00A0· ср, 14 жовтня, ", cut.Find(".hcp-action-when").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Choice_AnActionWithoutDataIsNotShown()
    {
        _client.Answer = new HelpChoice(null, null, HasClasses: false, Playful: true);
        var cut = Open("/me/feed");

        cut.WaitForAssertion(() => Assert.Equal(1, _client.Reads));
        Assert.Equal("Знайти заняття", Assert.Single(cut.FindAll(".hcp-action-title")).TextContent);
        Assert.Empty(cut.FindAll(".hcp-row--page"));
        Assert.Equal("/help", cut.Find("a.hcp-row--all").GetAttribute("href"));
    }

    [Fact]
    public void Choice_AFailedReadKeepsHelpReachable()
    {
        _client.Fails = true;
        var cut = Open("/calendar");

        cut.WaitForAssertion(() => Assert.Equal(1, _client.Reads));
        Assert.Single(cut.FindAll("a.hcp-action"));
        Assert.Single(cut.FindAll(".hcp-row--page"));
        Assert.Empty(cut.FindAll(".fwk-body"));
    }

    [Fact]
    public void ThePagesArticleOpensInTheSheet_AndOnePressLeadsBackToTheChoice()
    {
        var cut = Open("/calendar");
        Assert.Contains("Про цю сторінку", cut.Find(".hcp-row--page").TextContent, StringComparison.Ordinal);

        cut.Find(".hcp-row--page").Click();
        cut.WaitForAssertion(() => Assert.Equal("Як створити серію занять", cut.Find("h1.hv-title").TextContent.Trim()));
        Assert.Empty(cut.FindAll(".hcp"));
        Assert.Equal("/help/create-series", cut.Find("a.hca-full").GetAttribute("href"));

        Assert.Equal("‹ Чим допомогти?", cut.Find("button.hca-back").TextContent);
        cut.Find("button.hca-back").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hcp")));
        Assert.Empty(cut.FindAll(".hca"));
    }

    [Fact]
    public void SearchTakesThePlaceOfThePagesArticle_AndAFoundArticleOpensInTheSheet()
    {
        var cut = Open("/calendar");

        cut.Find(".hcp-search input").Input("абонемент");
        var found = cut.FindAll("button.hcp-row");
        Assert.InRange(found.Count, 1, 5);
        Assert.Empty(cut.FindAll(".hcp-row--page"));

        found[0].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hca")));

        _state.OpenChoice();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hcp")));
        cut.Find(".hcp-search input").Input("zzzz");
        Assert.Single(cut.FindAll(".hcp-empty"));
        Assert.Single(cut.FindAll("a.hcp-row--all"));
    }

    // #14041 — the app reads the articles over the network and draws the sheet anew once they are here.
    [Fact]
    public void WithNoArticlesRead_ThereIsNothingToSearch_AndTheHelpPageStaysReachable()
    {
        Services.AddSingleton<IHelpCatalogue>(new NoArticles());
        var cut = Open("/calendar");

        Assert.Empty(cut.FindAll(".hcp-search"));
        Assert.Empty(cut.FindAll(".hcp-row--page"));
        Assert.Equal("/help", cut.Find("a.hcp-row--all").GetAttribute("href"));
    }

    [Fact]
    public void ASheetDrawnAnewUnderAnOpenChoice_KeepsIt()
    {
        At("/calendar");
        _state.OpenChoice();

        Assert.Single(Draw<HelpSheet>().FindAll(".hcp"));
    }

    // #14041 — the app lives on after a sign-out: what was read for one person is never shown to the next, also when their answer comes late or not at all.
    [Fact]
    public async Task WhatWasReadForOnePerson_IsGoneForTheNext()
    {
        var next = PlatformActorId.From(Guid.NewGuid());
        var late = new TaskCompletionSource<HelpChoice>();
        var client = new PerPerson(actor => actor == Person ? late.Task : Task.FromException<HelpChoice>(new InvalidOperationException("test.down")));
        var state = new HelpChoiceState(client, Microsoft.Extensions.Logging.Abstractions.NullLogger<HelpChoiceState>.Instance);

        var first = state.EnsureAsync(Person);
        await state.EnsureAsync(next);
        late.SetResult(new HelpChoice(Again, Next, HasClasses: true, Playful: true));
        await first;
        Assert.Null(state.Current);

        await state.RefreshAsync(Person);
        Assert.NotNull(state.Current);

        // A key already on the screen is told at once, not when the answer comes.
        var told = new List<HelpChoice?>();
        state.Changed += () => told.Add(state.Current);
        var slow = state.EnsureAsync(next);
        Assert.Null(Assert.Single(told.Take(1)));
        await slow;
        Assert.Equal(2, told.Count);
        Assert.Null(state.Current);
    }

    [Theory]
    [InlineData(0, "сьогодні, 18:00")]
    [InlineData(1, "завтра, 18:00")]
    [InlineData(2, "ср, 14 жовтня, 18:00")]
    public void When_SaysTodayAndTomorrowInWords(int daysAhead, string expected)
    {
        var start = new DateTimeOffset(2026, 10, 14, 18, 0, 0, TimeSpan.FromHours(3));
        Assert.Equal(expected, HelpFormat.When(start, start.Date.AddDays(-daysAhead), "сьогодні, {0}", "завтра, {0}", CultureInfo.GetCultureInfo("uk")));
    }

    private void At(string path) => Services.GetRequiredService<NavigationManager>().NavigateTo(path);

    private IRenderedComponent<IComponent> Open(string path)
    {
        At(path);
        var cut = Draw<HelpSheet>();
        _state.OpenChoice();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hcp")));
        return cut;
    }

    private IRenderedComponent<IComponent> Draw<T>(Action<Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder>? more = null) where T : IComponent
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Person.Value.ToString())], "test"));
        return Render(b =>
        {
            b.OpenComponent<CascadingValue<Task<AuthenticationState>>>(0);
            b.AddAttribute(1, "Value", Task.FromResult(new AuthenticationState(user)));
            b.AddAttribute(2, "ChildContent", (RenderFragment)(c =>
            {
                c.OpenComponent<T>(0);
                more?.Invoke(c);
                c.CloseComponent();
            }));
            b.CloseComponent();
        });
    }

    private sealed class PerPerson(Func<PlatformActorId, Task<HelpChoice>> read) : IHelpChoiceClient
    {
        public Task<HelpChoice> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken) => read(actorId);
    }

    private sealed class NoArticles : IHelpCatalogue
    {
        public IReadOnlyList<HelpArticle> All => [];

        public IReadOnlyList<string> Failed => [];

        public HelpArticle? Find(string slug) => null;

        public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => [];

        public HelpArticle? ForRoute(string path) => null;

        public IReadOnlyList<HelpArticle> Search(string query) => [];
    }

    private sealed class FakeClient : IHelpChoiceClient
    {
        public HelpChoice Answer { get; set; } = new(null, null, HasClasses: true, Playful: false);

        public bool Fails { get; set; }

        public int Reads { get; private set; }

        public Task<HelpChoice> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            Assert.Equal(Person, actorId);
            Reads++;
            return Fails ? throw new InvalidOperationException("test.down") : Task.FromResult(Answer);
        }
    }
}
