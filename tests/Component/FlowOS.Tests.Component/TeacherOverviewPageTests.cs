using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Overview;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Tests.Component;

// #7468 layer 2 — the overview of a teacher (board OverviewTeacher): the same numbers as a space's over every class the teacher leads, «Де ви ведете» with whom each place pays, «лише оплати вам», and «Запити на заняття».
public sealed class TeacherOverviewPageTests : FlowOSTestContext
{
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly OverviewRange Current = new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero));
    private static readonly OverviewRange Previous = new(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), new DateTimeOffset(2026, 8, 31, 21, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero));

    private static TeacherOverview Full() => new(
        OverviewPeriod.Month, Current, Previous,
        Attendance: new OverviewCount(156, 139), Fill: new OverviewRatio(0.68, 0.64), Income: new OverviewMoney(1_260_000, 1_156_000), NewStudents: new OverviewNewStudents(9, 2, 7),
        Weeks: [new OverviewWeek(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 7), 38, false), new OverviewWeek(new DateOnly(2026, 10, 8), new DateOnly(2026, 10, 14), 44, true)],
        Places: [new TeacherPlaceRow(LeaderClassPlace.OwnSpace, Guid.NewGuid(), LeaderClassPaidTo.OwnSpace, 96), new TeacherPlaceRow(LeaderClassPlace.Personal, null, LeaderClassPaidTo.Leader, 42), new TeacherPlaceRow(LeaderClassPlace.Studio, Studio, LeaderClassPaidTo.Studio, 18)],
        HasClosedClass: true);

    [Fact]
    public void TheNumbers_AreTheTeachers_AndTheIncomeIsOnlyWhatIsPaidToThem()
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeClient(Full()));

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
            Assert.Equal("156", cut.Find("[data-testid=overview-attendance] .ov-num").TextContent);
            Assert.Equal("68%", cut.Find("[data-testid=overview-fill] .ov-num").TextContent);
            Assert.Contains("12 600", cut.Find("[data-testid=overview-income] .ov-num").TextContent.Replace(' ', ' '));
            Assert.Contains("лише оплати вам", cut.Find("[data-testid=overview-income]").TextContent);
            Assert.DoesNotContain("оренда", cut.Find("[data-testid=overview-income]").TextContent);
            Assert.Contains("↑ 9%", cut.Find("[data-testid=overview-income]").TextContent);
            Assert.Equal("9", cut.Find("[data-testid=overview-students] .ov-num").TextContent);
        });
    }

    [Fact]
    public void WhereYouLead_IsOneRowPerPlace_WithWhoIsPaidAndTheAttendance()
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeClient(Full()), studioName: "Йога-лофт «Тиша»");

            cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=overview-classes] .ov-row").Count));
            var rows = cut.FindAll("[data-testid=overview-classes] .ov-row").Select(r => r.TextContent.Trim()).ToList();
            Assert.Contains("Особисто", rows[1]);
            Assert.Contains("оплата вам", rows[1]);
            Assert.Contains("42", rows[1]);
            Assert.Contains("оплата студії", rows[2]);
            Assert.Contains("18", rows[2]);
            Assert.Contains("оплата простору", rows[0]);
            // The bars are shares of the fullest place.
            Assert.Equal(["100", "43", "18"], cut.FindAll("[data-testid=overview-classes] progress").Select(p => p.GetAttribute("value")!).ToList());
        });
    }

    [Fact]
    public void AForeignStudio_IsNamedAndCounted_AndNothingElseOfItIsShown()
    {
        var cut = RenderPage(new FakeClient(Full()), studioName: "Йога-лофт «Тиша»");

        cut.WaitForAssertion(() => Assert.Contains("Йога-лофт «Тиша»", cut.Markup));
        Assert.DoesNotContain("Capacity", cut.Markup);
    }

    [Theory]
    [InlineData(1, "1 новий")]
    [InlineData(5, "5 нових")]
    public void TheRequestsRow_DeclinesItsCount(int requests, string expected)
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeClient(Full()), requests: requests);

            cut.WaitForAssertion(() => Assert.Contains(expected, cut.Find("[data-testid=overview-demand]").TextContent));
        });
    }

    [Fact]
    public void TheRequestsRow_CarriesTheNumberOfOpenRequests_AndLeadsToTheirList()
    {
        InUkrainian(() =>
        {
            var cut = RenderPage(new FakeClient(Full()), requests: 2);

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-demand]")));
            var row = cut.Find("[data-testid=overview-demand]");
            Assert.Equal("/me/feed?group=bookings&view=interest", row.GetAttribute("href"));
            Assert.Contains("Запити на заняття", row.TextContent);
            Assert.Contains("2 нових", row.TextContent);
        });
    }

    [Fact]
    public void WithNoRequest_TheRowHasNoNumber()
    {
        var cut = RenderPage(new FakeClient(Full()), requests: 0);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-demand]")));
        Assert.Empty(cut.FindAll(".ov-demand-count"));
    }

    [Fact]
    public void BeforeTheFirstClosedClass_ThePageSaysThereIsNotEnoughData()
    {
        var empty = new TeacherOverview(OverviewPeriod.Month, Current, Previous, new OverviewCount(0, 0), null, new OverviewMoney(0, 0), new OverviewNewStudents(0, 0, 0), [], [], HasClosedClass: false);

        var cut = RenderPage(new FakeClient(empty));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=overview-empty]")));
        Assert.Equal("/practitioner/schedule", cut.Find(".ov-empty-action").GetAttribute("href"));
    }

    [Fact]
    public void ANumberThatCouldNotBeRead_IsADash()
    {
        var cut = RenderPage(new FakeClient(Full() with { Income = null }));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
        Assert.Equal("—", cut.Find("[data-testid=overview-income] .ov-num").TextContent);
        Assert.Equal("156", cut.Find("[data-testid=overview-attendance] .ov-num").TextContent);
    }

    [Fact]
    public void ChoosingAPeriod_ReadsTheOverviewAgain_AndThePersonsOwnSpaceIsPassed()
    {
        var client = new FakeClient(Full());
        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=overview-numbers]")));
        cut.FindAll(".ov-period")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal([OverviewPeriod.Month, OverviewPeriod.Week], client.Asked));
        Assert.Equal(Space, Assert.Single(client.OwnSpaces).Value);
    }

    [Fact]
    public void AFailedRead_ShowsAMessage_NotTheException()
    {
        var cut = RenderPage(new FakeClient(null, new InvalidOperationException("db down")));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ov-error")));
        Assert.DoesNotContain("db down", cut.Markup);
    }

    private static readonly Guid Space = Guid.NewGuid();

    // #13595 — board DeskOverviewTeacher: the teacher's sections row, «Огляд» current.
    [Fact]
    public void ThePage_DrawsTheTeacherSectionRow_WithOverviewCurrent()
    {
        var cut = RenderPage(Substitute.For<ITeacherOverviewClient>());

        cut.WaitForAssertion(() => Assert.Equal("/practitioner/overview", cut.Find("[data-testid=teacher-sections] a[aria-current=page]").GetAttribute("href")));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(ITeacherOverviewClient overview, string? studioName = null, int requests = 0)
    {
        Services.AddSingleton(overview);
        var interest = Substitute.For<ISessionInterestClient>();
        interest.GetInboxAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Enumerable.Range(0, requests).Select(_ => Row()).ToList());
        Services.AddSingleton(interest);
        var settings = Substitute.For<IStudioSettingsClient>();
        settings.GetAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(call => Task.FromResult<StudioSettingsDto?>(
            new StudioSettingsDto(studioName ?? "Простір", null, null, null, null, "Europe/Kyiv", false, false)));
        Services.AddSingleton(settings);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()), new Claim(FlowClaimTypes.TenantIdSnakeCase, Space.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TeacherOverviewPage>());
    }

    private static SessionInterestInboxRow Row() => new(
        new SessionInterestRequestDto(
            Guid.NewGuid(), PlatformActorId.New(), PlatformActorId.New(), new DateTimeOffset(2027, 9, 15, 12, 0, 0, TimeSpan.Zero), SessionFormat.Group, null,
            StudioHintId: null, RequestStatus.Open, new DateTimeOffset(2027, 9, 14, 9, 0, 0, TimeSpan.Zero), ResolvedAtUtc: null, null),
        "Анна", null);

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

    private sealed class FakeClient(TeacherOverview? overview, Exception? throws = null) : ITeacherOverviewClient
    {
        public List<OverviewPeriod> Asked { get; } = [];

        public IReadOnlyCollection<TenantId> OwnSpaces { get; private set; } = [];

        public Task<TeacherOverview> GetAsync(PlatformActorId teacher, IReadOnlyCollection<TenantId> ownSpaces, OverviewPeriod period, CancellationToken cancellationToken)
        {
            Asked.Add(period);
            OwnSpaces = ownSpaces;
            return throws is not null ? Task.FromException<TeacherOverview>(throws) : Task.FromResult(overview! with { Period = period });
        }
    }
}
