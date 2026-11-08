using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.WhatsNew;
using FlowOS.Web.WhatsNew;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// /me/whats-new against its canon spec (<c>docs/ui/pages/me/whats-new/spec.md</c>).
/// </summary>
public sealed class WhatsNewPageTests : FlowOSTestContext
{
    private readonly FakeChangelogSource _source = new();

    public WhatsNewPageTests() => Services.AddSingleton<IChangelogSource>(_source);

    private static ChangelogRelease Release(string window, DateOnly from, params ChangelogEntry[] entries) =>
        new(window, from, from.AddDays(6), entries);

    private static ChangelogEntry Entry(ChangelogAudience audience, string text, int issue) => new(audience, text, issue);

    private void Seed()
    {
        _source.Result = new ChangelogLoadResult(
        [
            Release("2026-W41", new DateOnly(2026, 10, 5),
                Entry(ChangelogAudience.Client, "Кнопка зворотного звʼязку", 6986),
                Entry(ChangelogAudience.Studio, "Привʼязка відгуку", 6988)),
            Release("2026-W40", new DateOnly(2026, 9, 28),
                Entry(ChangelogAudience.Practitioner, "Швидший запис", 6932)),
        ], []);
    }

    [Fact]
    public void NoReleases_ShowsTheNoUpdatesState_AndNoFilter()
    {
        var cut = Render<WhatsNewPage>();

        Assert.NotEmpty(cut.FindAll(".wn-state"));
        Assert.Empty(cut.FindAll(".wn-row"));
        Assert.Empty(cut.FindAll("[role=radiogroup]"));
    }

    [Fact]
    public void All_ListsEveryEntryNewestWindowFirst_WithAnAudienceTagOnEachRow()
    {
        Seed();

        var cut = Render<WhatsNewPage>();

        Assert.Equal(3, cut.FindAll(".wn-row").Count);
        Assert.Equal(2, cut.FindAll(".wn-win").Count);
        Assert.Contains("Кнопка зворотного звʼязку", cut.FindAll(".wn-row")[0].TextContent);
        Assert.Equal(3, cut.FindAll(".wn-tag").Count);
    }

    [Fact]
    public void AnAudienceFilter_ShowsOnlyThatAudience_HidesEmptyWindows_AndDropsTheTag()
    {
        Seed();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/whats-new?for=practitioner");

        var cut = Render<WhatsNewPage>();

        var rows = cut.FindAll(".wn-row");
        Assert.Single(rows);
        Assert.Contains("Швидший запис", rows[0].TextContent);
        Assert.Single(cut.FindAll(".wn-win"));
    }

    [Fact]
    public void AnUnknownFilterValue_FallsBackToAll()
    {
        Seed();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/whats-new?for=admins");

        var cut = Render<WhatsNewPage>();

        Assert.Equal(3, cut.FindAll(".wn-row").Count);
    }

    [Fact]
    public void AnAudienceWithNothing_SaysSoAndOffersShowAll()
    {
        _source.Result = new ChangelogLoadResult(
            [Release("2026-W41", new DateOnly(2026, 10, 5), Entry(ChangelogAudience.Client, "Тільки клієнтам", 1))], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/whats-new?for=studio");

        var cut = Render<WhatsNewPage>();

        Assert.Empty(cut.FindAll(".wn-row"));
        Assert.Single(cut.FindAll(".wn-state"));

        cut.Find(".wn-state .wn-link").Click();

        Assert.Single(cut.FindAll(".wn-row"));
    }

    [Fact]
    public void EachRow_LinksToItsIssueInTheProductRepo_InANewTab()
    {
        Seed();

        var cut = Render<WhatsNewPage>();

        var link = cut.FindAll(".wn-row")[0];
        Assert.Equal("https://github.com/DMykhalchenko/FlowOS/issues/6986", link.GetAttribute("href"));
        Assert.Contains("noopener", link.GetAttribute("rel"));
    }

    [Fact]
    public void AWeekThatFailedToParse_IsReportedInline_AndTheRestStillShows()
    {
        _source.Result = new ChangelogLoadResult(
            [Release("2026-W40", new DateOnly(2026, 9, 28), Entry(ChangelogAudience.Client, "Працює", 1))], ["2026-W41"]);

        var cut = Render<WhatsNewPage>();

        var alert = Assert.Single(cut.FindAll("[role=alert]"));
        Assert.Contains("2026-W41", alert.TextContent);
        Assert.Single(cut.FindAll(".wn-row"));
    }

    [Fact]
    public void MoreThanTwelveWindows_ShowTheNewestTwelve_UntilShowOlderIsPressed()
    {
        var releases = Enumerable.Range(0, 14)
            .Select(i => Release($"2026-W{41 - i:00}", new DateOnly(2026, 10, 5).AddDays(-7 * i),
                Entry(ChangelogAudience.Client, $"Зміна {i}", 100 + i)))
            .ToList();
        _source.Result = new ChangelogLoadResult(releases, []);

        var cut = Render<WhatsNewPage>();

        Assert.Equal(12, cut.FindAll(".wn-win").Count);

        cut.Find(".wn-more").Click();

        Assert.Equal(14, cut.FindAll(".wn-win").Count);
        Assert.Empty(cut.FindAll(".wn-more"));
    }

    private static IRenderedComponent<WhatsNewPage> RenderAs(WhatsNewPageTests t, params string[] roles) =>
        t.Render<WhatsNewPage>(ps => ps.AddCascadingValue(Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)).Append(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())), "test"))))));

    [Fact]
    public void ForMe_IsTheDefault_AndShowsOnlyWhatIsAddressedToThePersonsRoles()
    {
        Seed();

        var cut = RenderAs(this, FlowOSRoles.Teacher);

        var rows = cut.FindAll(".wn-row");
        Assert.Single(rows);
        Assert.Contains("Швидший запис", rows[0].TextContent);
        Assert.Equal("true", cut.FindAll(".wn-tab")[0].GetAttribute("aria-checked"));
    }

    [Fact]
    public void Everything_ShowsTheWholeChangelog_ForAnyRole()
    {
        Seed();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/whats-new?for=all");

        var cut = RenderAs(this, FlowOSRoles.Teacher);

        Assert.Equal(3, cut.FindAll(".wn-row").Count);
        Assert.Equal("true", cut.FindAll(".wn-tab")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void ASentenceRepeatedInSeveralSections_IsOneRow_WithAllItsAudiencesInTheTag()
    {
        _source.Result = new ChangelogLoadResult(
        [
            Release("2026-W41", new DateOnly(2026, 10, 5),
                Entry(ChangelogAudience.Practitioner, "Спільна зміна", 1),
                Entry(ChangelogAudience.Studio, "Спільна зміна", 1),
                Entry(ChangelogAudience.Client, "Для всіх", 2),
                Entry(ChangelogAudience.Studio, "Для всіх", 2),
                Entry(ChangelogAudience.Practitioner, "Для всіх", 2)),
        ], []);

        var cut = Render<WhatsNewPage>();

        var tags = cut.FindAll(".wn-tag").Select(t => t.TextContent).ToList();
        Assert.Equal(["host · teacher", "all"], tags);
    }

    [Fact]
    public void AReleaseThatCameOutAfterTheLastVisit_WearsTheNewDot_AnOlderOneDoesNot()
    {
        Seed();
        Services.AddSingleton<IWhatsNewViewClient>(new FakeViews(new DateTimeOffset(2026, 10, 5, 0, 0, 0, TimeSpan.Zero)));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/whats-new?for=all");

        var cut = RenderAs(this, FlowOSRoles.Teacher);
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".wn-dot"), d => d.GetAttribute("data-new") == "true"));

        var dots = cut.FindAll(".wn-dot").Select(d => d.GetAttribute("data-new")).ToList();
        Assert.Equal(["true", "true", "false"], dots);
    }

    private sealed class FakeViews(DateTimeOffset? viewedAt) : IWhatsNewViewClient
    {
        public Task<int> CountNewAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task MarkViewedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<DateTimeOffset?> LastViewedAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(viewedAt);
    }

    private sealed class FakeChangelogSource : IChangelogSource
    {
        public ChangelogLoadResult Result { get; set; } = new([], []);

        public ChangelogLoadResult Load() => Result;
    }
}
