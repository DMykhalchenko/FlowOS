// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X44 (#11629) — «Мої абонементи»: what is still the person's under «Діють» (what is left, till when, «закінчується» in red), the finished under «Завершені», one quiet line when there is nothing. The tests
// render the English copy.
public sealed class MyMembershipsPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Until = new(2099, 12, 12, 0, 0, 0, TimeSpan.Zero);
    private readonly IStudentMembershipsClient _client = Substitute.For<IStudentMembershipsClient>();

    public MyMembershipsPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build()));
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(true);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static StudentMembershipView Held(string plan, string space, int left, int total, bool unlimited = false, bool expiring = false, bool lapsed = false, bool notStarted = false,
        bool paused = false, DateTimeOffset? until = null)
    {
        var finished = lapsed || (!unlimited && left <= 0);
        return new(Guid.NewGuid(), Guid.NewGuid(), space, plan, left, total, unlimited, "Active", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), until ?? Until,
            IsCurrent: !finished && !notStarted && !paused, IsExpiring: expiring, HasLapsed: lapsed, NotStarted: notStarted, IsPaused: paused, IsFinished: finished);
    }

    private void Holds(params StudentMembershipView[] rows) =>
        _client.GetMineAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<StudentMembershipView>>(rows));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Student"), new Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MyMembershipsPage>());
    }

    private static string Text(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(cut.Markup, "<[^>]+>", " "));

    [Fact]
    public void WhatIsStillTheirs_StandsUnderActive_WithWhatIsLeft_AndWhoGaveIt()
    {
        Holds(Held("Абонемент · 8 занять", "Простір Дихання", 5, 8), Held("Безліміт", "Синтез", 0, 0, unlimited: true), Held("Абонемент · 4 заняття", "Марія", 1, 4, expiring: true));

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("Active", text);
            Assert.Equal(3, cut.FindAll(".mm-row").Count);
            Assert.Equal(3, cut.FindAll(".mm-row .mm-chev svg").Count);
            Assert.Contains("5 of 8", text);
            Assert.Contains("unlimited", text);
            Assert.Contains("Простір Дихання · until 12 December", text);
            Assert.Equal("ending", cut.FindAll(".mm-sub--alert").Single().TextContent.Trim());
            Assert.Empty(cut.FindAll(".mm-row--finished"));
        });
    }

    [Fact]
    public void ASpentOrLapsedMembership_StandsUnderFinished_AndSaysWhy()
    {
        Holds(Held("Ще є", "Простір", 2, 8), Held("Витрачений", "Простір", 0, 8), Held("Закінчився", "Простір", 3, 8, lapsed: true, until: new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var finished = cut.FindAll(".mm-row--finished");
            Assert.Equal(2, finished.Count);
            Assert.Contains("used up", finished.Single(r => r.TextContent.Contains("Витрачений")).TextContent);
            Assert.Contains("term is over", finished.Single(r => r.TextContent.Contains("Закінчився")).TextContent);
            Assert.Contains("Finished", Text(cut));
        });
    }

    [Fact]
    public void AMembershipNotBegunOrPaused_IsNotFinished_ItStandsUnderActive()
    {
        Holds(Held("Ще не почався", "Простір", 8, 8, notStarted: true), Held("На паузі", "Простір", 4, 8, paused: true));

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".mm-row").Count);
            Assert.Empty(cut.FindAll(".mm-row--finished"));
            Assert.Contains("starts", cut.FindAll(".mm-row").Single(r => r.TextContent.Contains("Ще не почався")).TextContent);
            Assert.Contains("paused", cut.FindAll(".mm-row").Single(r => r.TextContent.Contains("На паузі")).TextContent);
        });
    }

    [Fact]
    public void NoMemberships_IsOneQuietLine_AndWhereToBuyOne()
    {
        Holds();

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("No memberships yet", Text(cut));
            Assert.Equal("/practitioners", cut.Find(".mm-empty a.mm-link").GetAttribute("href"));
            Assert.Empty(cut.FindAll(".mm-row"));
            Assert.Empty(cut.FindAll(".mm-group"));
        });
    }

    [Fact]
    public void ThePaymentsNote_LinksToMyPayments()
    {
        Holds(Held("Абонемент", "Простір", 5, 8));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("/me/payments", cut.Find(".mm-note a").GetAttribute("href")));
    }

    [Fact]
    public void ARow_OpensItsPanel_WithWhatItCoversAndTheTerm()
    {
        var row = Held("Абонемент · 8 занять", "Простір Дихання", 5, 8) with { Scope = FlowOS.Modules.Memberships.Domain.ValueObjects.PlanScope.Group | FlowOS.Modules.Memberships.Domain.ValueObjects.PlanScope.Online };
        Holds(row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/memberships?membership=" + row.MembershipId);

        _client.GetDetailAsync(default, default, default).ReturnsForAnyArgs(StudentMembershipDetail.Empty);
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fsh-sheet.fsh-sheet--beside-list"));
            Assert.Equal("group · online", cut.Find("[data-sheet=membership] [data-field=covers]").TextContent.Trim());
            Assert.Contains("days · until 12 Dec", cut.Find("[data-sheet=membership] [data-field=term]").TextContent);
            Assert.Contains("?membership=" + row.MembershipId, cut.Find("[data-membership]").GetAttribute("href"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Picked(StudentMembershipView row, StudentMembershipDetail detail)
    {
        Holds(row);
        _client.GetDetailAsync(Arg.Any<PlatformActorId>(), row.MembershipId, Arg.Any<CancellationToken>()).Returns(Task.FromResult(detail));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/memberships?membership=" + row.MembershipId);
        return RenderPage();
    }

    private static MembershipVisitView Visit(int day, string title) => new(new DateTimeOffset(2026, 11, day, 15, 0, 0, TimeSpan.Zero), title);

    [Fact]
    public void ThePanel_ListsTheNewestThreeVisits_AndShowsTheRestOnAsk()
    {
        var cut = Picked(Held("Абонемент", "Простір", 3, 8),
            new StudentMembershipDetail([Visit(25, "A"), Visit(21, "B"), Visit(18, "C"), Visit(15, "D"), Visit(12, "E")], null));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-field=visits] .mm-visit").Count));
        Assert.Equal("25 Nov · A", cut.FindAll(".mm-visit")[0].TextContent.Trim());
        var more = cut.Find(".mm-more");
        Assert.Equal("2 more", more.TextContent.Trim());

        more.Click();

        Assert.Equal(5, cut.FindAll(".mm-visit").Count);
        Assert.Empty(cut.FindAll(".mm-more"));
    }

    [Fact]
    public void ThePanel_SaysWhatWasPaid_AndWritesToTheSpace()
    {
        var row = Held("Абонемент", "Простір", 5, 8);
        var cut = Picked(row, new StudentMembershipDetail([], new MembershipPurchaseView(new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero), 240000)));

        cut.WaitForAssertion(() => Assert.Contains("Bought 12 November", cut.Find("[data-field=purchase]").TextContent));
        Assert.Equal("/me/payments", cut.Find("[data-field=purchase] a").GetAttribute("href"));
        Assert.Equal("/me/messages/c/new?space=" + row.TenantId, cut.Find("[data-testid=membership-write]").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-field=visits]"));
        Assert.Equal("active", cut.Find("[data-field=state]").TextContent.Trim());
    }

    [Fact]
    public void ATeachersMembership_WritesToTheTeacher_AndAnUnrecordedPriceIsNotShown()
    {
        var teacher = Guid.NewGuid();
        var cut = Picked(Held("Абонемент", "Марія", 1, 4, expiring: true) with { TeacherId = teacher }, StudentMembershipDetail.Empty);

        cut.WaitForAssertion(() => Assert.Equal("/me/messages/c/new?with=" + teacher, cut.Find("[data-testid=membership-write]").GetAttribute("href")));
        Assert.Empty(cut.FindAll("[data-field=purchase]"));
        Assert.Equal("ending", cut.Find("[data-field=state]").TextContent.Trim());
    }

    [Fact]
    public void Renew_BuysTheSamePlanAgain_AndAHandIssuedOneHasNoKey()
    {
        var plan = Guid.NewGuid();
        var cut = Picked(Held("Абонемент", "Простір", 1, 8, expiring: true) with { PlanId = plan, SpaceSlug = "prostir" }, StudentMembershipDetail.Empty);

        cut.WaitForAssertion(() => Assert.Equal($"/s/prostir/buy/{plan}", cut.Find("[data-testid=membership-renew]").GetAttribute("href")));
    }

    [Fact]
    public void AMembershipWithNoPlanToBuy_HasNoRenewKey()
    {
        var cut = Picked(Held("Абонемент", "Простір", 5, 8) with { SpaceSlug = "prostir" }, StudentMembershipDetail.Empty);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-sheet=membership]")));
        Assert.Empty(cut.FindAll("[data-testid=membership-renew]"));
    }

    [Fact]
    public void AMembershipBoughtAgain_IsNotAskedAboutInTheFeed()
    {
        var plan = Guid.NewGuid();
        var space = Guid.NewGuid();
        var ending = Held("Абонемент", "Простір", 1, 8, expiring: true) with { PlanId = plan, TenantId = space };
        var again = Held("Абонемент", "Простір", 8, 8) with { PlanId = plan, TenantId = space };

        Assert.Single(MembershipEnding.Of([ending]));
        Assert.Empty(MembershipEnding.Of([ending, again]));
        Assert.Single(MembershipEnding.Of([ending, again with { TenantId = Guid.NewGuid() }]));
    }

    [Fact]
    public void WithNothingPicked_OnAPhone_NoPanelIsOpen()
    {
        Holds(Held("Абонемент · 8 занять", "Простір Дихання", 5, 8));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mm-row")));
        Assert.Empty(cut.FindAll("[data-sheet=membership]"));
    }

    // DEC-451 (boards MyMembershipDetailShared, MyMembershipDetailMember).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASharedMembershipsPanel_ShowsTheOwnerThePeople_AndAMemberTheWayOut(bool owner)
    {
        var row = Held("Family · 8", "Синтез", 5, 8) with { IsShared = true, IsOwner = owner };
        Holds(row);
        IReadOnlyList<SharedMemberView> members = owner
            ? [new(Guid.NewGuid(), "Olena Koval", false, true, 2, null), new(Guid.NewGuid(), "Iryna Moroz", false, false, 1, null)]
            : [];
        _client.GetDetailAsync(Arg.Any<PlatformActorId>(), row.MembershipId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new StudentMembershipDetail([], null, new SharedMembershipView(owner, 4, owner ? string.Empty : "Olena Koval", members))));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/memberships?membership={row.MembershipId}");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("shared classes left", text);
            Assert.Equal(owner, text.Contains("People · 2 of 4", StringComparison.Ordinal));
            Assert.Equal(!owner, cut.FindAll("[data-action=leave]").Count == 1);
        });
    }

    // Board MembershipLeave: the key asks first, and only the second one leaves.
    [Fact]
    public void LeavingAsksFirst()
    {
        var row = Held("Family · 8", "Синтез", 5, 8) with { IsShared = true, IsOwner = false };
        Holds(row);
        _client.GetDetailAsync(Arg.Any<PlatformActorId>(), row.MembershipId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new StudentMembershipDetail([], null, new SharedMembershipView(false, 4, "Olena Koval", []))));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/memberships?membership={row.MembershipId}");
        var cut = RenderPage();
        cut.WaitForElement("[data-action=leave] button").Click();

        _client.DidNotReceiveWithAnyArgs().RemoveMemberAsync(default, default, default, default);
        cut.WaitForElement("[data-action=confirm-leave] button").Click();

        cut.WaitForAssertion(() => _client.Received(1).RemoveMemberAsync(Arg.Any<PlatformActorId>(), row.MembershipId, null, Arg.Any<CancellationToken>()));
    }

    // Boards MembershipInvite and MembershipInviteChild: the row is on the invite step only for a plan that takes children.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChildIsAddedFromTheInviteStep(bool allowsChildren)
    {
        var row = Held("Family · 8", "Синтез", 5, 8) with { IsShared = true, IsOwner = true };
        Holds(row);
        _client.GetDetailAsync(Arg.Any<PlatformActorId>(), row.MembershipId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new StudentMembershipDetail([], null, new SharedMembershipView(true, 4, string.Empty, [], allowsChildren, TakesInvites: true))));
        _client.CreateInviteAsync(Arg.Any<PlatformActorId>(), row.MembershipId, Arg.Any<CancellationToken>()).Returns(Task.FromResult("Q7KD92PX"));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/memberships?membership={row.MembershipId}");
        var cut = RenderPage();
        cut.WaitForElement("[data-action=invite] button").Click();
        cut.WaitForElement("[data-action=copy-invite]");
        Assert.EndsWith("/m/Q7KD92PX", cut.Find("[data-field=invite-link]").TextContent.Trim());

        Assert.Equal(allowsChildren, cut.FindAll("[data-action=add-child]").Count == 1);
        if (!allowsChildren)
            return;

        cut.Find("[data-action=add-child]").Click();
        // #13852 (board MembershipInviteChild): who may add a child is said before the key, with the way to the policy.
        Assert.Equal("/privacy", cut.Find(".mm-consent a").GetAttribute("href"));
        // The policy opens beside the sheet, so the name already typed stays.
        Assert.Equal("_blank", cut.Find(".mm-consent a").GetAttribute("target"));
        Assert.NotEmpty(cut.Find(".mm-consent").TextContent.Trim());
        cut.Find("input[name=child-name]").Change("Марко Коваль");
        cut.Find("[data-action=confirm-child] button").Click();
        cut.WaitForAssertion(() => _client.Received(1).AddChildAsync(Arg.Any<PlatformActorId>(), row.MembershipId, "Марко Коваль", Arg.Any<CancellationToken>()));
    }

    // #13905 — what the app's shell tells the page, and the page the shell.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderIn(ScreenReturn? back = null, ScreenFailure? failure = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Student"), new Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CascadingValue<ScreenReturn?>>(a => a
                .Add(p => p.Value, back)
                .AddChildContent<CascadingValue<ScreenFailure?>>(b => b.Add(p => p.Value, failure).AddChildContent<MyMembershipsPage>())));
    }

    [Fact]
    public void ClosingAPanelOpenedFromTheList_TakesThatStepBack()
    {
        var row = Held("Абонемент", "Простір", 5, 8);
        Holds(row);
        _client.GetDetailAsync(default, default, default).ReturnsForAnyArgs(StudentMembershipDetail.Empty);
        JSInterop.SetupVoid("history.back").SetVoidResult();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/memberships");
        var cut = RenderPage();
        var opened = cut.WaitForElement("[data-membership]");

        opened.Click();
        nav.NavigateTo(opened.GetAttribute("href")!);
        cut.WaitForElement(".fsh-sheet").KeyDown("Escape");

        cut.WaitForAssertion(() => JSInterop.VerifyInvoke("history.back"));
        Assert.Contains("?membership=", nav.Uri);
    }

    [Fact]
    public void ClosingAPanelOpenedByALink_GivesItsPlaceToTheList()
    {
        var cut = Picked(Held("Абонемент", "Простір", 5, 8), StudentMembershipDetail.Empty);

        cut.WaitForElement(".fsh-sheet").KeyDown("Escape");

        cut.WaitForAssertion(() => Assert.EndsWith("/me/memberships", Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Empty(JSInterop.Invocations["history.back"]);
    }

    [Fact]
    public void OnTheReturnFromTheBrowser_TheListIsReadAgain_AndAFailureLeavesItAsItWas()
    {
        var back = new ScreenReturn();
        Holds(Held("Абонемент", "Простір", 1, 8));
        var cut = RenderIn(back);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mm-row")));

        Holds(Held("Абонемент", "Простір", 1, 8), Held("Новий", "Простір", 8, 8));
        back.Tell();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".mm-row").Count));

        _client.GetMineAsync(default, default).ReturnsForAnyArgs(Task.FromException<IReadOnlyList<StudentMembershipView>>(new HttpRequestException("offline")));
        back.Tell();
        cut.WaitForAssertion(() => _client.ReceivedWithAnyArgs(3).GetMineAsync(default, default));
        Assert.Equal(2, cut.FindAll(".mm-row").Count);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AChildsNameBeingTyped_StaysOnTheReturnFromThePolicy()
    {
        var back = new ScreenReturn();
        var row = Held("Family · 8", "Синтез", 5, 8) with { IsShared = true };
        Holds(row);
        _client.GetDetailAsync(default, default, default).ReturnsForAnyArgs(new StudentMembershipDetail([], null, new SharedMembershipView(true, 4, string.Empty, [], true, TakesInvites: true)));
        _client.CreateInviteAsync(default, default, default).ReturnsForAnyArgs("Q7KD92PX");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/memberships?membership={row.MembershipId}");
        var cut = RenderIn(back);
        cut.WaitForElement("[data-action=invite] button").Click();
        cut.WaitForElement("[data-action=add-child]").Click();
        cut.WaitForElement("input[name=child-name]").Change("Марко");

        back.Tell();

        cut.WaitForAssertion(() => _client.ReceivedWithAnyArgs(2).GetMineAsync(default, default));
        Assert.Equal("Марко", cut.Find("input[name=child-name]").GetAttribute("value"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedRead_IsTheShellsFirst(bool dealtWith)
    {
        _client.GetMineAsync(default, default).ReturnsForAnyArgs(Task.FromException<IReadOnlyList<StudentMembershipView>>(new HttpRequestException("offline")));

        var cut = RenderIn(failure: _ => dealtWith);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[aria-busy=true]")));
        Assert.Equal(dealtWith ? 0 : 1, cut.FindAll("[data-action=retry]").Count);
    }

    [Fact]
    public void ASharedMembershipWhosePeopleWereNotRead_SaysSo_AndAsksAgain()
    {
        var row = Held("Family · 8", "Синтез", 5, 8) with { IsShared = true, IsOwner = false };
        Holds(row);
        _client.GetDetailAsync(default, default, default).ReturnsForAnyArgs(Task.FromException<StudentMembershipDetail>(new HttpRequestException("offline")));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/memberships?membership={row.MembershipId}");
        var cut = RenderPage();
        var again = cut.WaitForElement("[data-action=retry-detail] button");
        Assert.Empty(cut.FindAll("[data-sheet] [aria-busy=true]"));

        _client.GetDetailAsync(default, default, default).ReturnsForAnyArgs(new StudentMembershipDetail([], null, new SharedMembershipView(false, 4, "Olena Koval", [])));
        again.Click();

        cut.WaitForElement("[data-action=leave]");
        Assert.Empty(cut.FindAll("[data-action=retry-detail]"));
    }
}
