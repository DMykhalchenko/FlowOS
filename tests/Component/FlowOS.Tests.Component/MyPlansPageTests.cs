// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X44 (#11633) — «Мої плани» is a page of its own (boards MyPlans, MyPlansEmpty): the plans still going first, the finished ones under «Завершені · N», one line when there are none. The tests render
// the English copy.
public sealed class MyPlansPageTests : FlowOSTestContext
{
    private static readonly PlanOwner Studio = PlanOwner.Studio(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New());
    private readonly IEnrollmentClient _enrollments = Substitute.For<IEnrollmentClient>();

    public MyPlansPageTests() => Services.AddSingleton(_enrollments);

    private static StudentEnrollmentSummary Plan(string title, string? owner, int done, int total, string status = "Active", DateTimeOffset? completedAt = null,
        string form = "Steps", string? level = null, int? levelIndex = null, int levelCount = 0, int minutes = 0, int? goal = null) =>
        new(null, null, Studio, Guid.NewGuid(), Guid.NewGuid(), title, status, new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), completedAt, total, done, owner, form, level, levelIndex, levelCount, minutes, goal);

    private void Holds(params StudentEnrollmentSummary[] plans) =>
        _enrollments.GetEnrollmentsForActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>(plans));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Student"), new Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MyPlansPage>());
    }

    private static string Text(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(cut.Markup, "<[^>]+>", " "));

    [Fact]
    public void ThePlansStillGoing_AreRows_EachInItsOwnFormOfProgress()
    {
        Holds(
            Plan("Основи віньяси", "Марія Б.", 4, 8),
            Plan("Скрипка", "Марія Б.", 0, 0, form: "Levels", level: "Базовий", levelIndex: 1, levelCount: 3),
            Plan("Медитація", "Олена К.", 0, 0, form: "Hours", minutes: 12 * 60, goal: 40 * 60));

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll("a.mpl-row");
            Assert.Equal(3, rows.Count);
            var text = Text(cut);
            Assert.Contains("4 of 8", text);
            Assert.Contains("Базовий", text);
            Assert.Contains("12 of 40 h", text);
            Assert.Contains("Марія Б. · steps", text);
            Assert.Contains("Олена К. · practice hours", text);
            var steps = rows.First(r => r.TextContent.Contains("Основи віньяси"));
            Assert.Equal(8, steps.QuerySelectorAll(".mpl-bar > i").Length);
            Assert.Equal(4, steps.QuerySelectorAll(".mpl-bar > i.is-on").Length);
            var levels = rows.First(r => r.TextContent.Contains("Скрипка"));
            Assert.Equal(3, levels.QuerySelectorAll(".mpl-bar > i").Length);
            Assert.Equal(2, levels.QuerySelectorAll(".mpl-bar > i.is-on").Length);
            Assert.NotNull(rows.First(r => r.TextContent.Contains("Медитація")).QuerySelector("progress.mpl-bar--solid"));
        });
    }

    [Fact]
    public void AFinishedPlan_StandsUnderItsHead_WithNoBar_AndAPlanTheyLeftIsNotShown()
    {
        Holds(
            Plan("Ще йде", null, 1, 4),
            Plan("Хатха", "Марія Б.", 3, 3, status: "Completed", completedAt: new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)),
            Plan("Покинутий", null, 1, 4, status: "Withdrawn"));

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("a.mpl-row").Count);
            Assert.Contains("Completed · 1", Text(cut));
            Assert.DoesNotContain("Покинутий", Text(cut));
            var done = cut.FindAll("a.mpl-row").Single(r => r.TextContent.Contains("Хатха"));
            Assert.Contains("Finished", done.TextContent);
            Assert.Null(done.QuerySelector(".mpl-bar"));
        });
    }

    [Fact]
    public void NoPlans_IsOneLine_AndNoRow()
    {
        Holds();

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("You are not enrolled in any learning plan yet.", Text(cut));
            Assert.Empty(cut.FindAll("a.mpl-row"));
            Assert.Empty(cut.FindAll(".mpl-group"));
        });
    }

    [Fact]
    public void ARow_OpensThePlansSheetInTheCell_AsBefore()
    {
        var plan = Plan("Основи", null, 1, 4);
        Holds(plan);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal($"/me/feed?group=enrollments&item={plan.EnrollmentId}", cut.Find("a.mpl-row").GetAttribute("href")));
    }

    [Fact]
    public void TheBackLine_RaisesTheMenu()
    {
        Holds();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("/me/feed?menu=1", cut.Find("[data-testid='menu-back']").GetAttribute("href")));
    }

    [Fact]
    public void ThePlanNearestItsEnd_ComesFirst()
    {
        var rows = MyPlansRows.Build([Plan("Бета", null, 1, 8), Plan("Альфа", null, 7, 8), Plan("Гама", null, 4, 8)]);

        Assert.Equal(["Альфа", "Гама", "Бета"], rows.Active.Select(r => r.Title));
    }

    // #13921 — the app draws the same rows and opens a plan itself.
    [Fact]
    public async Task InTheApp_ARowIsOpenedByThePage_WhichIsGivenThePlansThatWereRead()
    {
        var plan = Plan("Основи", null, 1, 4);
        Holds(plan);
        IReadOnlyList<StudentEnrollmentSummary>? read = null;
        Guid? opened = null;

        var cut = RenderBody(onOpen: id => opened = id, onRead: plans => read = plans);

        cut.WaitForElement("a.mpl-row");
        await cut.InvokeAsync(() => cut.Find("a.mpl-row").Click());
        Assert.Equal(plan.EnrollmentId, opened);
        Assert.Equal(plan, Assert.Single(read!));
    }

    [Fact]
    public async Task ComingBack_ReadsThePlansAgain_AndAReadThatFailsLeavesThem()
    {
        var back = new ScreenReturn();
        Holds(Plan("Основи", null, 1, 4));
        var cut = RenderBody(back: back);
        cut.WaitForElement("a.mpl-row");

        Holds(Plan("Основи", null, 1, 4), Plan("Хатха", null, 0, 3));
        await cut.InvokeAsync(back.Tell);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a.mpl-row").Count));

        Fails();
        await cut.InvokeAsync(back.Tell);
        cut.WaitForAssertion(() => _enrollments.ReceivedWithAnyArgs(3).GetEnrollmentsForActorAsync(default, default));
        Assert.Equal(2, cut.FindAll("a.mpl-row").Count);
        Assert.Empty(cut.FindAll("[role='alert']"));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void AFailedRead_IsAskedOfTheHostFirst(bool hostShowsIt, int lines)
    {
        Fails();

        var cut = RenderBody(onFailure: _ => hostShowsIt);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[aria-busy='true']")));
        Assert.Equal(lines, cut.FindAll("[role='alert']").Count);
        Assert.Equal(lines, cut.FindAll("[data-action='retry']").Count);
    }

    private void Fails() =>
        _enrollments.GetEnrollmentsForActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<StudentEnrollmentSummary>>(new HttpRequestException("off")));

    private IRenderedComponent<MyPlansBody> RenderBody(Action<Guid>? onOpen = null, Action<IReadOnlyList<StudentEnrollmentSummary>>? onRead = null, ScreenReturn? back = null, ScreenFailure? onFailure = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        return Render<MyPlansBody>(p =>
        {
            p.AddCascadingValue(Task.FromResult(new AuthenticationState(user)));
            if (back is not null)
                p.AddCascadingValue(back);
            if (onFailure is not null)
                p.AddCascadingValue(onFailure);
            if (onOpen is not null)
                p.Add(b => b.OnOpen, onOpen);
            if (onRead is not null)
                p.Add(b => b.OnRead, onRead);
        });
    }
}
