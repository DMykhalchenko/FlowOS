// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.People;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13988 (boards PublicProfileBack, DeskPublicBack) — the page of a teacher as the app draws it.
public sealed class TeacherPageBodyTests : FlowOSTestContext
{
    private const string Host = "https://flowos.test";

    private static readonly DateTimeOffset Ahead = new(2099, 1, 4, 16, 0, 0, TimeSpan.Zero);

    private readonly ITeacherPageReader _pages = Substitute.For<ITeacherPageReader>();
    private readonly IMyTeachersPageReader _teachers = Substitute.For<IMyTeachersPageReader>();
    private readonly ILearningPlanOffersClient _plans = Substitute.For<ILearningPlanOffersClient>();
    private readonly Guid _actor = Guid.NewGuid();
    private readonly List<Guid> _booked = [];
    private int _left;

    public TeacherPageBodyTests()
    {
        Services.AddSingleton(_pages);
        Services.AddSingleton(_teachers);
        Services.AddSingleton(_plans);
    }

    private static TeacherPage Page(string slug, bool? favorite = false) => new(
        new PublicPractitionerProfileDto(Guid.NewGuid(), Guid.NewGuid(), "Teacher " + slug, slug, [new DisciplineDto("Vinyasa", "Yoga", "Wood")], [], null) { GalleryRefs = ["one.jpg"] },
        null,
        [new(Guid.NewGuid(), "syntez", "Синтез", "Hatha", Ahead, Ahead.AddHours(1))],
        [], [], [], null, 0, false, [], false, null, null, favorite);

    private void Answers(TeacherPage page) => _pages.ReadAsync(page.Profile.Slug, new PlatformActorId(_actor), Arg.Any<CancellationToken>()).Returns(page);

    private IRenderedComponent<TeacherPageBody> Draw(string slug, Func<Exception, bool>? failure = null) => Render<TeacherPageBody>(p => p
        .Add(x => x.ActorId, _actor).Add(x => x.Slug, slug).Add(x => x.MediaHost, Host).Add(x => x.OnFailure, failure)
        .Add(x => x.OnBook, EventCallback.Factory.Create<Guid>(this, _booked.Add)).Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _left++)));

    [Fact]
    public void ThePhoto_IsTheSites()
    {
        Answers(Page("olena"));

        Assert.StartsWith(Host + "/media/one.jpg", Draw("olena").Find("img.pub-hero-photo").GetAttribute("src"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheMainKeyAndARowOfTheSchedule_GiveTheClassToTheHost()
    {
        var page = Page("olena");
        Answers(page);
        var cut = Draw("olena");

        await cut.Find(".pub-hero-book").ClickAsync(new());
        await cut.Find("#pub-sessions .sbd-row").ClickAsync(new());

        Assert.Equal([page.Sessions[0].SlotId, page.Sessions[0].SlotId], _booked);
    }

    [Fact]
    public async Task TheBackKey_IsAlwaysThere_AndBelongsToTheHost()
    {
        Answers(Page("olena"));
        var cut = Draw("olena");

        var back = cut.Find(".pub-hero-back");
        Assert.False(back.HasAttribute("hidden"));
        await back.ClickAsync(new());

        Assert.Equal(1, _left);
    }

    [Fact]
    public async Task Favourite_IsOnePress_AndTheKeySaysWhatIsSoNow()
    {
        var page = Page("olena");
        Answers(page);
        _teachers.SetFavoriteAsync(default, default, default, default).ReturnsForAnyArgs([]);
        var cut = Draw("olena");
        Assert.Equal("false", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));

        await cut.Find(".pub-hero-fav").ClickAsync(new());
        Assert.Equal("true", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));
        await cut.Find(".pub-hero-fav").ClickAsync(new());
        Assert.Equal("false", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));

        var teacher = new PlatformActorId(page.Profile.ActorId);
        await _teachers.Received(1).SetFavoriteAsync(new PlatformActorId(_actor), teacher, true, Arg.Any<CancellationToken>());
        await _teachers.Received(1).SetFavoriteAsync(new PlatformActorId(_actor), teacher, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFavouriteThatWasNotTaken_LeavesTheKeyAsItWas_AndSaysSo()
    {
        Answers(Page("olena"));
        _teachers.SetFavoriteAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        var cut = Draw("olena");

        await cut.Find(".pub-hero-fav").ClickAsync(new());

        Assert.Equal("false", cut.Find(".pub-hero-fav").GetAttribute("aria-pressed"));
        Assert.NotEmpty(cut.FindAll(".pub-hero-notice"));
    }

    // #14051 — the sheet stands at its address, and the host takes it away: the app has a history of its own.
    [Fact]
    public async Task ThePlansSoldAsAGift_AreASheetOfThePage_ClosedByTheHost()
    {
        var plan = new TeacherMembershipPlanDto(Guid.NewGuid(), "Basic", 4, false, 30, 80000, true, PlanScope.Group, GiftValidMonths: 6);
        Answers(Page("olena") with { Gifts = [plan] });
        var closed = 0;

        var cut = Render<TeacherPageBody>(p => p
            .Add(x => x.ActorId, _actor).Add(x => x.Slug, "olena").Add(x => x.Sheet, "gifts")
            .Add(x => x.OnSheetClose, EventCallback.Factory.Create(this, () => closed++)));

        Assert.NotEmpty(cut.FindAll("a[href='/p/olena?sheet=gifts']"));
        Assert.Equal($"/p/olena/buy/{plan.Id}", cut.Find("[data-testid='teacher-gift-plans'] .tg-row").GetAttribute("href"));
        await cut.InvokeAsync(() => cut.FindComponent<FlowSheet>().Instance.OnClose.InvokeAsync());
        Assert.Equal(1, closed);
        Assert.DoesNotContain("/p/olena", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ATeacherWhoSellsNothingAsAGift_HasNeitherTheKeyNorTheSheet()
    {
        Answers(Page("olena"));

        var cut = Render<TeacherPageBody>(p => p.Add(x => x.ActorId, _actor).Add(x => x.Slug, "olena").Add(x => x.Sheet, "gifts"));

        Assert.NotEmpty(cut.FindAll(".pub-hero-book"));
        Assert.Empty(cut.FindAll("a[href='/p/olena?sheet=gifts']"));
        Assert.Empty(cut.FindAll("[data-testid='teacher-gift-plans']"));
    }

    // #14065 — the learning plans stand at the addresses of the page, and the host takes them away.
    [Theory]
    [InlineData("learning", null, "[data-testid=public-plans-list]", "/p/olena")]
    [InlineData(null, "basics", "[data-testid=public-plan-start]", "/p/olena?sheet=learning")]
    public async Task TheLearningPlans_AreSheetsOfThePage_ClosedByTheHost(string? sheet, string? plan, string drawn, string under)
    {
        Answers(Page("olena"));
        _plans.GetAsync(PlanPageKind.Teacher, "olena", new PlatformActorId(_actor), Arg.Any<CancellationToken>()).Returns([new(Guid.NewGuid(), "basics", "Basics", PathForm.Steps, null, null, 0, null, 0, [])]);
        var closed = new List<string>();

        var cut = Render<TeacherPageBody>(p => p
            .Add(x => x.ActorId, _actor).Add(x => x.Slug, "olena").Add(x => x.Sheet, sheet).Add(x => x.Plan, plan)
            .Add(x => x.OnPlansClose, EventCallback.Factory.Create<string>(this, closed.Add)));

        Assert.Contains("Teacher olena", cut.Find(drawn + " .pp-sub").TextContent, StringComparison.Ordinal);
        await cut.InvokeAsync(() => cut.FindComponents<FlowSheet>().Single(s => s.Markup.Contains("pp-title", StringComparison.Ordinal)).Instance.OnClose.InvokeAsync());
        Assert.Equal([under], closed);
    }

    [Fact]
    public void ThePlans_AreNotRead_WhileNoneIsOpened()
    {
        Answers(Page("olena"));
        Draw("olena");

        Assert.Empty(_plans.ReceivedCalls());
    }

    [Fact]
    public void OnesOwnLearningPlan_HasNoKey_AndAnotherTeachersHas()
    {
        var page = Page("olena");
        Answers(page);
        _pages.ReadAsync("olena", new PlatformActorId(page.Profile.ActorId), Arg.Any<CancellationToken>()).Returns(page);
        _plans.GetAsync(PlanPageKind.Teacher, "olena", Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([new(Guid.NewGuid(), "basics", "Basics", PathForm.Steps, null, null, 0, null, 0, [])]);

        Assert.Empty(Render<TeacherPageBody>(p => p.Add(x => x.ActorId, page.Profile.ActorId).Add(x => x.Slug, "olena").Add(x => x.Plan, "basics")).FindAll("button.pp-start"));
        Assert.Single(Render<TeacherPageBody>(p => p.Add(x => x.ActorId, _actor).Add(x => x.Slug, "olena").Add(x => x.Plan, "basics")).FindAll("button.pp-start"));
    }

    [Fact]
    public void OnesOwnPage_HasNoFavouriteKey()
    {
        Answers(Page("olena", favorite: null));

        var cut = Draw("olena");

        Assert.NotEmpty(cut.FindAll(".pub-hero-book"));
        Assert.Empty(cut.FindAll(".pub-hero-fav"));
    }

    [Fact]
    public async Task AnAddressWithNoTeacher_SaysSo_AndLeadsBack()
    {
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs((TeacherPage?)null);

        var cut = Draw("nobody");

        Assert.NotEmpty(cut.FindAll(".tpb-absent"));
        Assert.Empty(cut.FindAll(".pub-hero-screen"));
        await cut.Find(".tpb-back").ClickAsync(new());
        Assert.Equal(1, _left);
    }

    [Fact]
    public async Task AFailure_OffersToReadAgain()
    {
        var page = Page("olena");
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs(_ => throw new HttpRequestException("no network"), _ => page);
        var cut = Draw("olena");
        Assert.Empty(cut.FindAll(".tpb-absent"));

        await cut.FindAll(".tpb button").Last().ClickAsync(new());

        Assert.NotEmpty(cut.FindAll(".pub-hero-screen"));
    }

    [Fact]
    public void AnEndedSession_IsTheHostsToAnswer()
    {
        var ended = new InvalidOperationException("signed out");
        _pages.ReadAsync(default!, default, default).ThrowsAsyncForAnyArgs(ended);
        Exception? told = null;

        var cut = Draw("olena", e =>
        {
            told = e;
            return true;
        });

        Assert.Same(ended, told);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AnotherTeachersPage_TakesThePlaceOfThisOne()
    {
        Answers(Page("olena"));
        Answers(Page("daria"));
        var cut = Draw("olena");

        cut.Render(p => p.Add(x => x.Slug, "daria"));

        Assert.Equal("Teacher daria", cut.Find(".pub-name").TextContent.Trim());
    }
}
