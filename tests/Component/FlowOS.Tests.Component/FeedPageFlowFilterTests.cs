// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// FlowFilter on the studio's «Розклад» (#8115, spec-first #8114): the FAB is mounted there and nowhere else, a chosen discipline
// narrows the list and is named by a line at the «зараз» end, and «Скинути» puts every row back.
public sealed class FeedPageFlowFilterTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageFlowFilterTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void TheHostsRozklad_CarriesTheFilter_AtRest()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");

        cut.WaitForAssertion(() => Assert.Contains("Віньяса-клас", cut.Markup));
        Assert.Single(cut.FindAll(".ff-fab"));
        Assert.Empty(cut.FindAll(".ff-badge"));
        Assert.Empty(cut.FindAll(".fd-filter-line"));
    }

    // S2b (#8171): every feed cell carries the filter, the teacher's «Розклад» included.
    [Fact]
    public void TheTeachersRozklad_CarriesTheFilterToo()
    {
        var cut = RenderFeed(FlowOSRoles.Teacher, $"/me/feed?group={FeedGroupPolicy.ScheduleId}");

        cut.WaitForAssertion(() => Assert.Contains("Віньяса-клас", cut.Markup));
        Assert.Single(cut.FindAll(".ff-fab"));
    }

    private static void OpenCategory(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label)
    {
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat").First(c => c.GetAttribute("aria-label")!.StartsWith(label)).Click();
    }

    // The fan, as the board FeedFan draws it: a single category names its value even at rest — «Період · Усе», «Вид · Відкриті» — and the disciplines come last.
    [Fact]
    public void TheFan_ListsSearch_Period_View_Discipline_InThatOrder_WithTheDefaultsNamed()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");
        cut.WaitForAssertion(() => Assert.Contains("Хатха-клас", cut.Markup));

        cut.Find(".ff-fab").Click();

        var names = cut.FindAll(".ff-fan-label").Select(l => l.TextContent.Replace("\u00A0", " ").Trim()).ToList();
        Assert.Equal(4, names.Count);
        Assert.Equal("Search", names[0]);
        Assert.Equal("Period · All", names[1]);
        Assert.StartsWith("View · ", names[2]);
        Assert.Equal("Discipline", names[3]);
        Assert.Empty(cut.FindAll(".ff-badge"));
    }

    [Fact]
    public void PickingAPeriod_NarrowsTheList_NamesItInTheLine_AndResetPutsThePeriodBack()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");
        cut.WaitForAssertion(() => Assert.Contains("Хатха-клас", cut.Markup));

        OpenCategory(cut, "Period");
        cut.FindAll(".ff-seg .seg-item").First(o => o.TextContent.Contains("Week")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Week", cut.Find(".fd-filter-line .fd-filter-phone").TextContent));
        cut.Find(".ff-fab").Click();
        Assert.Equal("1", cut.Find(".ff-badge").TextContent);

        cut.Find(".fd-filter-line button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-filter-line")));
        Assert.Empty(cut.FindAll(".ff-badge"));
    }

    [Fact]
    public void PickingTheDefaultPeriod_AgainIsNotANarrowing()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");
        cut.WaitForAssertion(() => Assert.Contains("Хатха-клас", cut.Markup));

        OpenCategory(cut, "Period");
        cut.FindAll(".ff-seg .seg-item").First(o => o.TextContent.Contains("All")).Click();

        Assert.Empty(cut.FindAll(".fd-filter-line"));
        Assert.Empty(cut.FindAll(".ff-badge"));
    }

    [Fact]
    public void PickingAnotherView_IsNamedInTheLine_AndResetGoesBackToTheFirst()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");
        cut.WaitForAssertion(() => Assert.Contains("Хатха-клас", cut.Markup));

        OpenCategory(cut, "View");
        cut.FindAll(".ff-seg .seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains("Ранкова чернетка", cut.Markup));
        Assert.NotEmpty(cut.Find(".fd-filter-line .fd-filter-phone").TextContent);
        Assert.Contains($"view={FeedGroupPolicy.ViewDrafts}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void PickingADiscipline_NarrowsTheList_NamesItInTheLine_AndResetPutsEveryRowBack()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");
        cut.WaitForAssertion(() => Assert.Contains("Хатха-клас", cut.Markup));

        OpenCategory(cut, "Discipline");
        var option = cut.FindAll(".ff-option")[0];
        var label = option.TextContent.Trim();
        option.Click();

        string[] titles = ["Віньяса-клас", "Інь-клас", "Хатха-клас"];
        Assert.Single(titles, t => cut.Markup.Contains(t));
        cut.Find(".ff-fab").Click();
        Assert.Equal("1", cut.Find(".ff-badge").TextContent);
        Assert.Contains(label, cut.Find(".fd-filter-line").TextContent);

        cut.Find(".fd-filter-line button").Click();

        Assert.Contains("Віньяса-клас", cut.Markup);
        Assert.Contains("Хатха-клас", cut.Markup);
        Assert.Empty(cut.FindAll(".fd-filter-line"));
        Assert.Empty(cut.FindAll(".ff-badge"));
    }

    [Fact]
    public void ADisciplineChoice_IsDropped_WhenTheSubViewChanges_SoDraftsAreNotEmptiedByIt()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}");
        cut.WaitForAssertion(() => Assert.Contains("Хатха-клас", cut.Markup));
        OpenCategory(cut, "Discipline");
        var chosen = cut.FindAll(".ff-option")[0].TextContent.Trim();

        cut.FindAll(".ftb-views .seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains("Ранкова чернетка", cut.Markup));
        // The drafts view is itself a narrowing now (named in the line), but the discipline is gone from it: the drafts rows carry none.
        Assert.DoesNotContain(chosen, cut.Find(".fd-filter-line .fd-filter-phone").TextContent);
    }

    [Fact]
    public void ADisciplineCategory_IsNotDrawn_WhenTheCellCarriesFewerThanTwo()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}&view={FeedGroupPolicy.ViewDrafts}");
        cut.WaitForAssertion(() => Assert.Contains("Ранкова чернетка", cut.Markup));

        cut.Find(".ff-fab").Click();

        Assert.DoesNotContain(cut.FindAll(".ff-cat"), c => c.GetAttribute("aria-label")!.StartsWith("Discipline"));
        Assert.Contains(cut.FindAll(".ff-cat"), c => c.GetAttribute("aria-label")!.StartsWith("Search"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string role, string url)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new FoldedClassesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, role),
        ], "test"));

        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static FeedEventItemDto Class(string title, string discipline, int days) =>
        new(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(days), DateTimeOffset.UtcNow.AddDays(days).AddHours(1), "Студія", "Марія Б.", DisciplineKey: discipline);

    private static SlotFeedItem Draft(string title) =>
        new(new ScheduleSlotDto(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(3), DateTimeOffset.UtcNow.AddDays(3).AddHours(1),
            10, "Draft", InstructorActorId: null, InstructorDisplayName: ""), "Draft");

    // «Розклад» as the store folds it, per facet; «Відкриті» carries three classes of three disciplines, «Чернетки» a slot with none.
    private sealed class FoldedClassesFeedStore : IActiveFeedStore
    {
        private static readonly IReadOnlyList<IEventFeedItem> Open =
            [Class("Віньяса-клас", "vinyasa", 2), Class("Інь-клас", "yin", 3), Class("Хатха-клас", "hatha", 4)];
        private static readonly IReadOnlyList<IEventFeedItem> Drafts = [Draft("Ранкова чернетка")];

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var (id, openRole) = roles.Contains(FlowOSRoles.Host) ? (FeedGroupPolicy.StudioId, FeedRole.Host)
                : roles.Contains(FlowOSRoles.Teacher) ? (FeedGroupPolicy.ScheduleId, FeedRole.Teacher)
                : (null, FeedRole.Student);
            if (id is null)
                return Task.FromResult<IReadOnlyList<FeedGroup>>([]);

            FeedGroup open = new(id, "Feed.ViewClassesOpen", true, openRole, (_, _) => Task.FromResult(Open), ViewId: FeedGroupPolicy.ViewOpen);
            FeedGroup drafts = new(id, "Feed.ViewClassesDrafts", false, FeedRole.Slots, (_, _) => Task.FromResult(Drafts), ViewId: FeedGroupPolicy.ViewDrafts);
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                open with { LabelKey = "Feed.GroupStudio", ViewId = null, SubViews = [open, drafts] },
            ]);
        }
    }

    private sealed class NullAssist : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
