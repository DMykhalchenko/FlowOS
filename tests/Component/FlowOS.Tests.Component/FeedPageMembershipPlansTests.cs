using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Memberships;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #3731 — «Види абонементів», the new MembershipPlan admin catalog, built straight into a feed cell (same shape as
// «Товари», #2512 — no time, attention orders it, the row's next-move is the edit form).
public sealed class FeedPageMembershipPlansTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageMembershipPlansTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    // The heart of this fold: a plan has no timestamp, so the row must not print one.
    [Fact]
    public void MembershipPlansCell_RowsShowNoTime_BecauseAPlanHasNone()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([Item("8 visits a month")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        Assert.Empty(cut.FindAll(".fc-rtime"));
        Assert.Empty(cut.FindAll(".fc-rwhen"));
    }

    // With no time to order by, ATTENTION orders the cell: a withdrawn plan is what the operator has yet
    // to deal with, so it leads.
    [Fact]
    public void MembershipPlansCell_WithdrawnSitsAboveZaraz_ActiveBelow()
    {
        var active = Item("12 visits a month");
        var withdrawn = Item("Summer trial", isActive: false);

        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([active, withdrawn]));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count));
        var rows = cut.FindAll(".fd .fd-item");

        Assert.Contains("Summer trial", rows[0].TextContent);
        Assert.Contains("12 visits a month", rows[1].TextContent);
        Assert.Equal("true", rows[1].GetAttribute("data-fd-now"));
    }

    [Fact]
    public void MembershipPlansCell_RowOpensTheEditForm()
    {
        var plan = Item("8 visits a month");
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([plan]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        cut.Find(".fc-card").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith($"/admin/memberships/plans/{plan.Plan.Id}/edit", nav.Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void MembershipPlansCell_CreateTrigger_StaysReachable_WhenTheCatalogueIsEmpty()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Equal("/admin/memberships/plans/new", cut.Find(".fd-ct a.asr").GetAttribute("href"));
        Assert.Contains("No plans yet", cut.Find(".fd-empty-msg").TextContent);
    }

    // #4023 — an ACTIVE plan's context eyebrow is blank by design (no status to report), and the avatar's
    // letter used to come from that eyebrow alone, so FlowAvatar fell to its literal "?" default beside a
    // perfectly well-named plan. The letter now falls through to the essence line — the plan's own name.
    [Fact]
    public void MembershipPlansCell_ActivePlanAvatar_TakesItsLetterFromThePlanName_NotAQuestionMark()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([Item("Абонемент на 8 занять")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        var avatar = cut.Find(".fc-avatar");

        Assert.DoesNotContain("?", avatar.TextContent, StringComparison.Ordinal);
        Assert.Contains("А", avatar.TextContent, StringComparison.Ordinal);
    }

    // #4023 — the detail line is visits · validity · price, so its glyph must not be the hall's pin. The
    // assertion is on the RENDERED svg, not on the projection's MetaIcon string: the defect was that
    // FlowCard hardcoded the pin, so a test reading the item back would have passed with the bug in place.
    [Fact]
    public void MembershipPlansCell_MetaLine_CarriesTheMembershipGlyph_NotTheLocationPin()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([Item("8 visits a month")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-loc")));
        var glyph = cut.Find(".fc-loc svg");

        Assert.Equal("membership", glyph.GetAttribute("aria-label"));
    }

    // The control for the test above: an ordinary event row still draws the pin, so "membership" above is
    // evidence the projection chose it — not evidence that the pin stopped rendering for everyone.
    [Fact]
    public void EventRow_MetaLine_StillCarriesTheLocationPin()
    {
        var cut = Render<FlowCard>(parameters => parameters.Add(p => p.Item, new PinnedEventRow()));

        var glyph = cut.Find(".fc-loc svg");

        Assert.Equal("location-pin", glyph.GetAttribute("aria-label"));
    }

    // #4023 — the same plan reads «2400 ₴» on /s/{slug} and /s/{slug}/buy/{planId}; the cell where the
    // operator priced it must not spell that one number a second way.
    [Fact]
    public void MembershipPlansCell_Price_IsWrittenTheWayTheStorefrontWritesIt()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([Item("8 visits a month")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-loc-name")));
        var meta = cut.Find(".fc-loc-name").TextContent;

        Assert.Contains("1200 ₴", meta, StringComparison.Ordinal);
        Assert.DoesNotContain("UAH", meta, StringComparison.Ordinal);
    }

    // A CONTENT-FREE eyebrow is not an empty one: PractitionerDiscoveryFeedSource composes its context by
    // joining disciplines with " · ", so a row with none yields separators and no content. An empty-or-blank
    // test lets that through and draws «·» as the avatar's letter — the same defect as the "?", one rung
    // quieter, because a punctuation glyph reads as a rendering hiccup rather than as a wrong statement.
    [Theory]
    [InlineData(" · ")]
    [InlineData("   ")]
    [InlineData("")]
    public void Row_WhoseEyebrowCarriesNoLetter_TakesItsInitialFromTheEssence(string eyebrow)
    {
        var cut = Render<FlowCard>(parameters => parameters.Add(p => p.Item, new PinnedEventRow
        {
            Instructor = null,
            Eyebrow = eyebrow,
            Practice = "Ранкова Хатха",
        }));

        Assert.Equal("Р", cut.Find(".fc-avatar text").TextContent);
    }

    // The control: "?" is still what a row that names nothing anywhere renders — the fallback widened the
    // ladder, it did not delete its last rung.
    [Fact]
    public void Row_ThatNamesNothingAtAll_StillRendersTheQuestionMark()
    {
        var cut = Render<FlowCard>(parameters => parameters.Add(p => p.Item, new PinnedEventRow
        {
            Instructor = null,
            Eyebrow = " · ",
            Practice = "—",
        }));

        Assert.Equal("?", cut.Find(".fc-avatar text").TextContent);
    }

    private sealed record PinnedEventRow : IEventFeedItem
    {
        // A stable literal, not Guid.NewGuid(): a property that answers differently on every read is a
        // non-deterministic double the day the row gains an @key or any identity-based re-render.
        public string? Instructor { get; init; } = "Олена";
        public string Eyebrow { get; init; } = "Синтез";
        public string Practice { get; init; } = "Ранкова Хатха";

        public Guid Id => new("4023e0e0-0000-4000-8000-000000000001");
        public string Title => Practice;
        public string? AccentElement => "wood";
        public FeedItemKind Kind => FeedItemKind.Schedule;
        public DateTimeOffset FeedTime => DateTimeOffset.UtcNow;
        public DateTimeOffset StartUtc => DateTimeOffset.UtcNow.AddHours(2);
        public DateTimeOffset EndUtc => DateTimeOffset.UtcNow.AddHours(3);
        public string? InstructorName => Instructor;
        public string? InstructorPhotoUrl => null;
        public string StudioName => Eyebrow;
        public string? Location => "Головний зал";
        public int CapacityTotal => 0;
        public int? CapacityBooked => null;
        public Guid? BookingId => null;
    }

    // #6267 — the retired cell's link (the /admin/memberships/plans redirect used to write it) lands on
    // «Абонементи» with its «Plans» sub-view open: the fold keeps the promise the old id made.
    [Fact]
    public void RetiredMembershipPlansLink_OpensTheMembershipsCell_OnItsPlansView()
    {
        var cut = RenderFeed(new FoldedMembershipsFeedStore([Item("8 visits a month")]),
            $"/me/feed?group={FeedGroupPolicy.MembershipPlansId}");

        cut.WaitForAssertion(() => Assert.Contains("8 visits a month", cut.Markup));
        var views = cut.FindAll(".ftb-views .seg-item");
        Assert.Equal(["Issued", "Plans"], views.Select(e => e.TextContent.Trim()));
        Assert.Equal("true", views[1].GetAttribute("aria-checked"));
        // The plan catalogue is timeless, so its plate carries no period key (§6a-subview).
        Assert.Empty(cut.FindAll(".ftb-period-key"));
        // Its own create trigger survives the fold (#6267 AC: the plan FORM, not the CreateMenu).
        Assert.Contains("/admin/memberships/plans/new", cut.Markup);
        // The address bar takes the cell's live name, not the alias.
        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains($"group={FeedGroupPolicy.MembershipsId}", uri);
        Assert.Contains($"view={FeedGroupPolicy.ViewPlans}", uri);
        Assert.DoesNotContain(FeedGroupPolicy.MembershipPlansId, uri);
    }

    // Switching back to the default view writes the cell with NO ?view= (a bare ?group= means the default),
    // leaves the plans' rows behind, and — «Issued» being dated — brings the period key back.
    [Fact]
    public void SwitchingToTheIssuedView_RewritesTheUrl_AndBringsThePeriodKeyBack()
    {
        var cut = RenderFeed(new FoldedMembershipsFeedStore([Item("8 visits a month")]),
            $"/me/feed?group={FeedGroupPolicy.MembershipsId}&view={FeedGroupPolicy.ViewPlans}");
        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.Contains("8 visits a month", cut.Markup));

        cut.FindAll(".ftb-views .seg-item")[0].Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("8 visits a month", cut.Markup));
        Assert.Contains($"group={FeedGroupPolicy.MembershipsId}", nav.Uri);
        Assert.DoesNotContain("view=", nav.Uri);
        Assert.Single(cut.FindAll(".ftb-period-key"));
        Assert.Equal("true", cut.FindAll(".ftb-views .seg-item")[0].GetAttribute("aria-checked"));
    }

    // A ?group=/?view= is supplied by navigating the NavigationManager (bUnit contract) — and only after
    // every service is registered, because the first lookup seals the container.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(IActiveFeedStore store, string? url = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        if (url is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static MembershipPlanFeedItem Item(string name, bool isActive = true) =>
        new(new MembershipPlanDto(Guid.NewGuid(), name, 8, false, 30, 120000, isActive),
            isActive ? string.Empty : "Withdrawn");

    private sealed class MembershipPlansOnlyFeedStore(IReadOnlyList<MembershipPlanFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.MembershipPlansId, "Feed.GroupMembershipPlans", AllowsCreate: false, FeedRole.MembershipPlans,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
            ]);
    }

    // «Абонементи» as the store folds it (§6a-subview): the cell is its default «Issued» view, with the plan
    // catalogue as its second sub-view — same Id, its own Role and loader.
    private sealed class FoldedMembershipsFeedStore(IReadOnlyList<MembershipPlanFeedItem> plans) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            FeedGroup issued = new(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipsIssued", AllowsCreate: false, FeedRole.Memberships,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]), ViewId: FeedGroupPolicy.ViewIssued);
            FeedGroup catalogue = new(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipPlans", AllowsCreate: false, FeedRole.MembershipPlans,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. plans]), ViewId: FeedGroupPolicy.ViewPlans);
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                issued with { LabelKey = "Feed.GroupMemberships", ViewId = null, SubViews = [issued, catalogue] },
            ]);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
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
