// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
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

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fsh-sheet.fsh-sheet--beside-list"));
            Assert.Equal("group · online", cut.Find("[data-sheet=membership] [data-field=covers]").TextContent.Trim());
            Assert.Contains("12 December", cut.Find("[data-sheet=membership] [data-field=term]").TextContent);
            Assert.Contains("?membership=" + row.MembershipId, cut.Find("[data-membership]").GetAttribute("href"));
        });
    }

    [Fact]
    public void WithNothingPicked_OnAPhone_NoPanelIsOpen()
    {
        Holds(Held("Абонемент · 8 занять", "Простір Дихання", 5, 8));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mm-row")));
        Assert.Empty(cut.FindAll("[data-sheet=membership]"));
    }
}
