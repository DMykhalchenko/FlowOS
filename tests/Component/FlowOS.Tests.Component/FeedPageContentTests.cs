using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2510 — «Сторінки», the folded /admin/content index. What must hold: a DRAFT sits above «зараз» (it is
// what the operator has yet to do), the row opens the EDITOR (it navigates — the editor is a form, not a
// sheet), and the create trigger survives an empty cell.
public sealed class FeedPageContentTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageContentTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    // The axis, and the whole reason status is not mere decoration here: a draft is unfinished work, so it
    // leads — even when a published page was updated more recently.
    [Fact]
    public void ContentCell_PutsDraftsAboveZaraz_AndPublishedBelow()
    {
        var staleDraft = Item("Half-written page", ContentPageStatus.Draft, DateTimeOffset.UtcNow.AddDays(-30));
        var freshLive = Item("About us", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-1));
        var oldLive = Item("Pricing", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-10));

        var cut = RenderFeed(new ContentOnlyFeedStore([freshLive, oldLive, staleDraft]));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));
        var rows = cut.FindAll(".fd .fd-item");

        Assert.Contains("Half-written page", rows[0].TextContent);
        Assert.Contains("About us", rows[1].TextContent);
        Assert.Contains("Pricing", rows[2].TextContent);

        // «зараз» is the boundary: the first non-draft row is the top of the settled half.
        Assert.Equal("true", rows[1].GetAttribute("data-fd-now"));
        Assert.Null(rows[0].GetAttribute("data-fd-now"));
    }

    // Unlike «Досягнення», this row DOES open something, so it keeps the chevron and the click.
    [Fact]
    public void ContentCell_RowOpensTheEditor_SoItStaysClickable()
    {
        var page = Item("About us", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-1));
        var cut = RenderFeed(new ContentOnlyFeedStore([page]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        var card = cut.Find(".fc-card");
        Assert.Equal("button", card.GetAttribute("role"));
        Assert.Single(cut.FindAll(".fc-open"));

        card.Click();

        // It NAVIGATES to the editor rather than opening a detail sheet — the editor is a form (§6).
        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith($"/admin/content/{page.Page.Id}", nav.Uri, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".ev-shell"));
    }

    // #5013 — THE ENTRY POINT. The Practitioner Content Hub (`/practitioner/content`) had none at all:
    // the gear item the canon named was removed by the ratified #2132 settings-ring redesign, page-canon
    // §5a forbids putting it back (a content destination is not a setting), and nothing replaced it — so
    // a practitioner could hold a populated, publicly-live page and have no in-product way to open it.
    //
    // Wearing TEACHER, this cell is that entry point: its rows lead to the actor's own editor.
    [Fact]
    public void ContentCell_WearingTeacher_OpensThePractitionerHub_NotTheStudioEditor()
    {
        var page = Item("About me", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-1));
        var cut = RenderFeedAs(new ContentOnlyFeedStore([page]), AppFacet.Teacher, FlowOSRoles.Teacher, withTenant: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        cut.Find(".fc-card").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() =>
            Assert.EndsWith($"/practitioner/content/{page.Page.Id}", nav.Uri, StringComparison.Ordinal));
        Assert.DoesNotContain("/admin/content", nav.Uri, StringComparison.Ordinal);
    }

    // The create trigger has to agree with the rows. Two hardcoded paths would be a working list whose
    // create link files the new page in somebody else's Content Hub — and that reads as a permissions
    // bug, not a routing one, which is what makes it expensive to find.
    [Fact]
    public void ContentCell_WearingTeacher_CreatesInThePractitionerHub()
    {
        var cut = RenderFeedAs(new ContentOnlyFeedStore([]), AppFacet.Teacher, FlowOSRoles.Teacher, withTenant: false);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Equal("/practitioner/content/new", cut.Find(".fd-ct a.asr").GetAttribute("href"));
    }

    // THE CONTROL, and the more important half: a host must still reach the STUDIO's editor. Getting this
    // wrong would fix an unreachable hub by making the studio's pages unreachable instead — the same
    // defect mirrored, which is exactly the risk that held #5013 open while the facet question was open.
    [Fact]
    public void ContentCell_WearingHost_StillOpensTheStudioEditor()
    {
        var page = Item("About us", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-1));
        var cut = RenderFeedAs(new ContentOnlyFeedStore([page]), AppFacet.Host, FlowOSRoles.Host, withTenant: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        cut.Find(".fc-card").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith($"/admin/content/{page.Page.Id}", nav.Uri, StringComparison.Ordinal));
        Assert.Equal("/admin/content/new", cut.Find(".fd-ct a.asr").GetAttribute("href"));
    }

    // #3760 — EndUtc is the page's UpdatedAt, always in the past, so the class/slot «Відбулося» past-mark
    // would read on every row and say nothing (same bug and same fix as «Клієнти», #3373).
    [Fact]
    public void ContentCell_NeverShowsThePastMark()
    {
        var page = Item("About us", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-10));
        var cut = RenderFeed(new ContentOnlyFeedStore([page]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.DoesNotContain("fc-card--past", cut.Find(".fc-card").ClassList);
    }

    [Fact]
    public void ContentCell_CreateTrigger_StaysReachable_WhenThereAreNoPages()
    {
        var cut = RenderFeed(new ContentOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Equal("/admin/content/new", cut.Find(".fd-ct a.asr").GetAttribute("href"));
        Assert.Contains("No pages yet", cut.Find(".fd-empty-msg").TextContent);
        // No assist barrel: this cell offers its own create affordance, not the generic one.
        Assert.Empty(cut.FindAll(".fd-empty-action"));
    }

    // #4799/component-canon §4b made a Detail hint mandatory for a create trigger not self-evident
    // from icon+title alone. #6271/#6272 (epic #6263) narrowed that rule: rung 1 of the "where a hint
    // goes when it leaves the row" ladder deletes a hint that restates the title outright, which
    // «Опублікувати нову сторінку студії» did against «Опублікувати нову сторінку» — this is the
    // #4799 exemption applied, not a relaxation of it. No Detail renders here any more.
    [Fact]
    public void ContentCell_CreateTrigger_CarriesNoHint()
    {
        var cut = RenderFeed(new ContentOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Empty(cut.FindAll(".fd-ct .asr-detail"));
    }

    // #4446 — the branch used to render straight off `_items`, bypassing the `Visible` search filter
    // every other Visible-based branch (Slots, Bookings, ...) already applies.
    [Fact]
    public void ContentCell_Search_FiltersRowsByTitle()
    {
        var about = Item("About us", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-1));
        var pricing = Item("Pricing", ContentPageStatus.Published, DateTimeOffset.UtcNow.AddDays(-2));
        var cut = RenderFeed(new ContentOnlyFeedStore([about, pricing]));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count));

        SearchFeedFor("About");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("About us", cut.Markup);
            Assert.DoesNotContain("Pricing", cut.Markup);
        });

        SearchFeedFor("zzzznonexistentxyz");

        // A search-filtered-to-zero result must not trigger the "no pages yet" empty message.
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("About us", cut.Markup);
            Assert.DoesNotContain("Pricing", cut.Markup);
        });
        Assert.Empty(cut.FindAll(".fd-empty"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(ContentOnlyFeedStore store)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    // #5013 — the same cell wearing a chosen facet. `ActiveFacetRoles` asks IsActiveAsync, not what the
    // person holds, so the facet must be SET as well as claimed: a host who also teaches is a Teacher
    // here only while wearing Teacher, which is precisely the case this fix exists for.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeedAs(
        ContentOnlyFeedStore store, AppFacet facet, string role, bool withTenant)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);

        List<Claim> claims =
        [
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, role),
        ];
        if (withTenant) claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static ContentPageFeedItem Item(string title, ContentPageStatus status, DateTimeOffset updatedAt) =>
        new(
            new ContentPageListItemDto(Guid.NewGuid(), title.ToLowerInvariant().Replace(' ', '-'), title,
                status.ToString(), status == ContentPageStatus.Published ? updatedAt : null, updatedAt),
            status.ToString(),
            "/pages/flow-kyiv/x");

    private sealed class ContentOnlyFeedStore(IReadOnlyList<ContentPageFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.ContentId, "Feed.GroupContent", AllowsCreate: false, FeedRole.Content,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
            ]);
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
