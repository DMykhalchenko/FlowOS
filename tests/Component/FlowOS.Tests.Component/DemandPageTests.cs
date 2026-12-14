using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Demand;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7469 — «Попит» (boards Demand, DemandEmpty, DeskDemand, DeskDemandEmpty): the two groups of GetSpaceDemandQuery, never a name, «Створити» into the wizard.
public sealed class DemandPageTests : FlowOSTestContext
{
    private static readonly SpaceDemandDto TwoGroups = new(
        [new SessionRequestDemandRow(DayOfWeek.Wednesday, 19, SessionFormat.Group, 6), new SessionRequestDemandRow(DayOfWeek.Saturday, 10, SessionFormat.Individual, 3)],
        [new DisciplineInterestRow("Звукотерапія", 11)]);

    [Fact]
    public void Groups_AreRowsWithACount_AndNoName()
    {
        InUkrainian(() =>
        {
            Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(TwoGroups));

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=demand-row]").Count));
            Assert.Contains("середа · 19:00", cut.Markup);
            Assert.Contains("групове", cut.Markup);
            Assert.Contains("6 людей", cut.Markup);
            Assert.Contains("3 людини", cut.Markup);
            Assert.Contains("11 людей", cut.Markup);
        });
    }

    // D52-X91 (boards DemandLed, DemandLedPast): the group is a sheet on a phone, so it opens by a tap on a row and never on its own; wide shows it beside the list either way (the css decides).
    [Fact]
    public void TheGroupSheetOpensByATapOnARow_AndClosesWithItsX()
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(TwoGroups));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=demand-row]").Count));
        Assert.Empty(cut.FindAll(".fmd-detail-open"));

        cut.FindAll("button[name=demand-choose]")[1].Click();
        Assert.Single(cut.FindAll(".fmd-detail-open"));
        Assert.Single(cut.FindAll(".fmd--sheet"));

        cut.Find("button[name=demand-close]").Click();
        Assert.Empty(cut.FindAll(".fmd-detail-open"));
    }

    [Fact]
    public void CreateOnARequestRow_OpensTheWizardWithTheDaysTimeAndFormat()
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(TwoGroups));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=demand-create]")));
        var hrefs = cut.FindAll("a[data-testid=demand-create]").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains("/admin/schedule/new?days=wed&from=19:00&format=group", hrefs);
        Assert.Contains("/admin/schedule/new?days=sat&from=10:00&format=individual", hrefs);
    }

    [Fact]
    public void CreateOnADisciplineRow_OpensTheWizardWithTheDiscipline()
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(TwoGroups));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=demand-create]")));
        var hrefs = cut.FindAll("a[data-testid=demand-create]").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains($"/admin/schedule/new?discipline={Uri.EscapeDataString("Звукотерапія")}", hrefs);
    }

    [Fact]
    public void ChoosingARow_ShowsItsPanelWithTheMainKey()
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(TwoGroups));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dgp-key")));
        cut.Find(".dgp-key").Click();
        Assert.EndsWith("/admin/schedule/new?days=wed&from=19:00&format=group", Services.GetRequiredService<NavigationManager>().Uri);

        cut.FindAll("[data-testid=demand-row]")[1].Click();
        cut.Find(".dgp-key").Click();

        Assert.EndsWith("/admin/schedule/new?days=sat&from=10:00&format=individual", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void NoGroup_ShowsOneLineAndNoAction()
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(new SpaceDemandDto([], [])));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=demand-empty]")));
        Assert.Empty(cut.FindAll("[data-testid=demand-create]"));
        Assert.Empty(cut.FindAll(".dgp-key"));
    }

    [Fact]
    public void NotOwnerOrAdministrator_ShowsAMessage_NotTheRawCode()
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient(null, new InvalidOperationException("relationships.space_demand_forbidden")));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dem-error")));
        Assert.DoesNotContain("relationships.space_demand_forbidden", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid=demand-row]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()), new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<DemandPage>());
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

    private sealed class FakeDemandClient(SpaceDemandDto? demand, Exception? throws = null) : ISpaceDemandClient
    {
        public Task<SpaceDemandDto> GetAsync(PlatformActorId actor, TenantId space, string timeZoneId, CancellationToken cancellationToken) =>
            throws is not null ? Task.FromException<SpaceDemandDto>(throws) : Task.FromResult(demand!);
    }
}

public sealed class DemandFormatterTests
{
    [Theory]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(11, false)]
    [InlineData(12, false)]
    [InlineData(14, false)]
    [InlineData(22, true)]
    [InlineData(100, false)]
    public void UsesFewForm_FollowsTheUkrainianPlural(int people, bool few) =>
        Assert.Equal(few, DemandFormatter.UsesFewForm(people));

    [Fact]
    public void RequestHref_NamesTheDayTheHourAndTheFormat() =>
        Assert.Equal("/admin/schedule/new?days=mon&from=07:00&format=group", DemandFormatter.RequestHref(new SessionRequestDemandRow(DayOfWeek.Monday, 7, SessionFormat.Group, 4)));

    [Fact]
    public void DisciplineHref_EscapesTheName() =>
        Assert.Equal("/admin/schedule/new?discipline=Hatha%20yoga%20%26%20breath", DemandFormatter.DisciplineHref(new DisciplineInterestRow("Hatha yoga & breath", 7)));
}
