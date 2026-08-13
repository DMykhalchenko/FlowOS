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

namespace FlowOS.Tests.Component;

// #3731 — «Тарифи», the new MembershipPlan admin catalog, built straight into a feed cell (same shape as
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
        public string? StudioPhotoUrl => null;
        public string StudioName => Eyebrow;
        public string? Location => "Головний зал";
        public int CapacityTotal => 0;
        public int? CapacityBooked => null;
        public Guid? BookingId => null;
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(MembershipPlansOnlyFeedStore store)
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
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
