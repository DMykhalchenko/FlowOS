using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Analytics;
using FlowOS.Web.Overview;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7468 — the overview of a space (boards Overview, OverviewEmpty, DeskOverview): the four numbers with their comparison, the weeks as bars with a table behind them, the classes by fill, the row «Попит», and what a number that
// could not be read looks like (a dash, never a zero).
public sealed class AnalyticsPageTests : FlowOSTestContext
{
    private static readonly OverviewRange Current = new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero));
    private static readonly OverviewRange Previous = new(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), new DateTimeOffset(2026, 8, 31, 21, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero));

    private static OverviewWeek Week(int firstDay, int attendance, bool unfinished = false) =>
        new(new DateOnly(2026, 10, firstDay), new DateOnly(2026, 10, firstDay + 6), attendance, unfinished);

    private static SpaceOverview Full() => new(
        OverviewPeriod.Month, Current, Previous,
        Attendance: new OverviewCount(186, 166),
        Fill: new OverviewRatio(0.72, 0.68),
        Income: new OverviewIncome(3_980_000, 840_000, 4_422_000),
        NewStudents: new OverviewNewStudents(14, 2, 11),
        Weeks: [Week(1, 38), Week(8, 44), Week(15, 41), Week(22, 47, unfinished: true)],
        Classes: [new OverviewClassFill("Вечірня віньяса", [DayOfWeek.Monday, DayOfWeek.Wednesday], new TimeOnly(19, 0), 8, 0.94), new OverviewClassFill("Хатха", [DayOfWeek.Tuesday], new TimeOnly(8, 0), 4, 0.61)],
        HasClosedClass: true);

    [Fact]
    public void TheFourNumbers_AreShownWithTheirComparison()
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeOverviewClient(Full()));

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
            Assert.Equal("186", cut.Find("[data-testid=overview-attendance] .ov-num").TextContent);
            Assert.Contains("↑ 12% до вересня", cut.Find("[data-testid=overview-attendance]").TextContent);
            Assert.Equal("72%", cut.Find("[data-testid=overview-fill] .ov-num").TextContent);
            Assert.Contains("↑ 4", cut.Find("[data-testid=overview-fill]").TextContent);
            Assert.Contains("учні 39 800 ₴ · оренда 8 400 ₴", cut.Find("[data-testid=overview-income]").TextContent.Replace('\u00a0', ' '));
            Assert.Equal("14", cut.Find("[data-testid=overview-students] .ov-num").TextContent);
            Assert.Contains("2 повернулися", cut.Find("[data-testid=overview-students]").TextContent);
        });
    }

    // #13830 — a screen reader hears the bar's label, so the word follows the number.
    [Theory]
    [InlineData(1, "1 відвідування")]
    [InlineData(2, "2 відвідування")]
    [InlineData(5, "5 відвідувань")]
    [InlineData(11, "11 відвідувань")]
    [InlineData(21, "21 відвідування")]
    public void AWeekBar_IsReadOutWithTheWordDeclined(int visits, string expected)
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeOverviewClient(Full() with { Weeks = [Week(1, visits), Week(8, visits, unfinished: true)] }));

            cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ov-bar-col").Count));
            var labels = cut.FindAll(".ov-bar-col").Select(b => b.GetAttribute("aria-label")!).ToList();
            Assert.EndsWith(": " + expected, labels[0]);
            Assert.Contains(": " + expected + ", ", labels[1]);
        });
    }

    [Theory]
    [InlineData(1, "1 visit")]
    [InlineData(21, "21 visits")]
    public void AWeekBar_InEnglish_HasASingular(int visits, string expected)
    {
        var original = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("en");
            var cut = RenderPage(new FakeOverviewClient(Full() with { Weeks = [Week(1, visits)] }));

            cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ov-bar-col")));
            Assert.EndsWith(": " + expected, cut.Find(".ov-bar-col").GetAttribute("aria-label"));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = original;
        }
    }

    [Theory]
    [InlineData(1, "1 повернувся", "з них повернувся 1")]
    [InlineData(2, "2 повернулися", "з них повернулись 2")]
    [InlineData(21, "21 повернувся", "з них повернувся 21")]
    public void TheReturnedStudents_AreDeclined(int returned, string phone, string desk)
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeOverviewClient(Full() with { NewStudents = new OverviewNewStudents(14, returned, 11) }));

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-students]")));
            Assert.Equal(phone, cut.Find("[data-testid=overview-students] .ov-ph-only").TextContent);
            Assert.Equal(desk, cut.Find("[data-testid=overview-students] .ov-note.ov-dk-only").TextContent);
        });
    }

    [Fact]
    public void TheWeeks_AreBarsOfOneColour_AndTheUnfinishedWeekIsLighter()
    {
        var cut = RenderPage(new FakeOverviewClient(Full()));

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ov-bar-col").Count));
        Assert.Single(cut.FindAll(".ov-bar--unfinished"));
        Assert.Equal(3, cut.FindAll(".ov-bar:not(.ov-bar--unfinished)").Count);
        Assert.Contains("ov-h-100", cut.FindAll(".ov-bar")[3].GetAttribute("class"));
    }

    [Fact]
    public void ATapOnTheChart_ShowsTheTableOfTheSameWeeks_AndTheKeyGoesBack()
    {
        var cut = RenderPage(new FakeOverviewClient(Full()));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ov-bars-key")));
        cut.Find(".ov-bars-key").Click();

        Assert.Equal(4, cut.FindAll(".ov-table tbody tr").Count);
        Assert.Empty(cut.FindAll(".ov-bar-col"));
        cut.Find(".ov-eyebrow-key").Click();
        Assert.Equal(4, cut.FindAll(".ov-bar-col").Count);
    }

    [Fact]
    public void TheClasses_AreRowsWithABar_FullestFirst()
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeOverviewClient(Full()));

            cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=overview-classes] .ov-row").Count));
            var first = cut.FindAll("[data-testid=overview-classes] .ov-row")[0].TextContent;
            Assert.Contains("Вечірня віньяса", first);
            Assert.Contains("пн, ср · 19:00", first);
            Assert.Contains("94%", first);
        });
    }

    // «Попит» is the last row and leads to the demand page; its count is the number of groups of 3+ people.
    [Fact]
    public void TheDemandRow_CarriesTheNumberOfGroups_AndLeadsToTheDemandPage()
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeOverviewClient(Full()), new SpaceDemandDto(
                [new SessionRequestDemandRow(DayOfWeek.Wednesday, 19, SessionFormat.Group, 6), new SessionRequestDemandRow(DayOfWeek.Saturday, 10, SessionFormat.Individual, 3)],
                [new DisciplineInterestRow("Звукотерапія", 11)]));

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-demand]")));
            var row = cut.Find("[data-testid=overview-demand]");
            Assert.Equal("/admin/demand", row.GetAttribute("href"));
            Assert.Contains("3 запити від 3+ людей", row.TextContent);
        });
    }

    // A number that could not be read is a dash — not a zero nobody measured — and the sections that could be read still answer.
    [Fact]
    public void ANumberThatCouldNotBeRead_IsADash_AndTheRestStillAnswers()
    {
        var overview = Full() with { Income = null, Attendance = null };

        var cut = RenderPage(new FakeOverviewClient(overview));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
        Assert.Equal("—", cut.Find("[data-testid=overview-attendance] .ov-num").TextContent);
        Assert.Equal("—", cut.Find("[data-testid=overview-income] .ov-num").TextContent);
        Assert.Equal("72%", cut.Find("[data-testid=overview-fill] .ov-num").TextContent);
        Assert.DoesNotContain("0 ₴", cut.Find("[data-testid=overview-income]").TextContent);
    }

    [Fact]
    public void WithoutAComparison_NoArrowIsShown()
    {
        var overview = Full() with { Attendance = new OverviewCount(12, 0), Fill = new OverviewRatio(0.5, null) };

        var cut = RenderPage(new FakeOverviewClient(overview));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
        Assert.DoesNotContain("↑", cut.Find("[data-testid=overview-attendance]").TextContent);
        Assert.DoesNotContain("↓", cut.Find("[data-testid=overview-fill]").TextContent);
    }

    [Fact]
    public void BeforeTheFirstClosedClass_ThePageSaysThereIsNotEnoughData_WithAWayToTheSchedule()
    {
        var overview = new SpaceOverview(OverviewPeriod.Month, Current, Previous, new OverviewCount(0, 0), null, new OverviewIncome(0, 0, 0), new OverviewNewStudents(0, 0, 0), [], [], HasClosedClass: false);

        var cut = RenderPage(new FakeOverviewClient(overview));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=overview-empty]")));
        Assert.Empty(cut.FindAll("[data-testid=overview-numbers]"));
        Assert.EndsWith("group=studio&view=all", cut.Find(".ov-empty-action").GetAttribute("href"));
    }

    // A space with money but no closed class still shows its numbers: the empty state is for a space with nothing at all.
    [Fact]
    public void MoneyWithoutAClosedClass_StillShowsTheNumbers()
    {
        var overview = new SpaceOverview(OverviewPeriod.Month, Current, Previous, new OverviewCount(0, 0), null, new OverviewIncome(500_000, 0, 0), new OverviewNewStudents(0, 0, 0), [], [], HasClosedClass: false);

        var cut = RenderPage(new FakeOverviewClient(overview));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
        Assert.Empty(cut.FindAll("[data-testid=overview-empty]"));
    }

    [Fact]
    public void ChoosingAPeriod_ReadsTheOverviewAgainForIt()
    {
        var client = new FakeOverviewClient(Full());
        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
        Assert.Equal([OverviewPeriod.Month], client.Asked);
        cut.FindAll(".ov-period")[2].Click();

        cut.WaitForAssertion(() => Assert.Equal([OverviewPeriod.Month, OverviewPeriod.Quarter], client.Asked));
        Assert.Equal("true", cut.FindAll(".ov-period")[2].GetAttribute("aria-checked"));
        Assert.Equal("false", cut.FindAll(".ov-period")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void AFailedRead_ShowsAMessage_NotTheException()
    {
        var cut = RenderPage(new FakeOverviewClient(null, new InvalidOperationException("db down")));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ov-error")));
        Assert.DoesNotContain("db down", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid=overview-numbers]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(ISpaceOverviewClient overview, SpaceDemandDto? demand = null)
    {
        Services.AddSingleton(overview);
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(demand ?? new SpaceDemandDto([], [])));
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()), new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<AnalyticsPage>());
    }

    private static void InUkrainian(Action body)
    {
        var original = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("uk");
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = original;
        }
    }

    private sealed class FakeOverviewClient(SpaceOverview? overview, Exception? throws = null) : ISpaceOverviewClient
    {
        public List<OverviewPeriod> Asked { get; } = [];

        public Task<SpaceOverview> GetAsync(TenantId tenant, OverviewPeriod period, CancellationToken cancellationToken)
        {
            Asked.Add(period);
            return throws is not null ? Task.FromException<SpaceOverview>(throws) : Task.FromResult(overview! with { Period = period });
        }
    }

    private sealed class FakeDemandClient(SpaceDemandDto demand) : ISpaceDemandClient
    {
        public Task<SpaceDemandDto> GetAsync(PlatformActorId actor, TenantId space, string timeZoneId, CancellationToken cancellationToken) => Task.FromResult(demand);
    }
}
