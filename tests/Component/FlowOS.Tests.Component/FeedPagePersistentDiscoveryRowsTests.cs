// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6844 — a POPULATED «Викладачі» / «Запити» cell must still say how to reach more: the empty state's card
// comes from the assist provider, which a populated cell never reaches, so without a persistent row the
// only road to another studio / more disciplines vanished the moment one row existed.
public sealed class FeedPagePersistentDiscoveryRowsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    public FeedPagePersistentDiscoveryRowsTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        JSInterop.SetupModule($"./js/flow-ring.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static PractitionerFeedItemDto PractitionerRow() => new(
        Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: Guid.NewGuid(), CollaborationStatus: null);

    private static CollaborationRequestFeedItem RequestRow() =>
        new(new CollaborationDto(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            nameof(CollaborationStatus.Invited), PorukaGranted: false,
            TenantName: "Синтез", TenantSlug: "syntez",
            InitiatedBy: CollaborationPartyRole.Practitioner,
            InvitedAt: DateTimeOffset.UtcNow.AddDays(-2)), Studio);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        string groupId, FeedRole role, params IEventFeedItem[] rows) => RenderFeedAt($"/me/feed?group={groupId}", groupId, role, rows);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeedAt(
        string url, string groupId, FeedRole role, params IEventFeedItem[] rows)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new SingleCellStore(groupId, role, rows));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        var auth = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, auth)
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void HostPractitionersCell_WithRows_OffersTheStudioDisciplinesRow()
    {
        // A link that names a person still lands on the cell (the bare cell ends in «Ведучі», #9352) — the cell stays where a collaboration is paused or ended.
        var cut = RenderFeedAt($"/me/feed?group={FeedGroupPolicy.PractitionersId}&item={Guid.NewGuid()}", FeedGroupPolicy.PractitionersId, FeedRole.Practitioners, PractitionerRow());

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find(".fd"));
            var key = cut.Find($"a.fha-cell[href='{RoleBasedFeedAssistProvider.Routes.StudioDisciplines}']");
            Assert.Contains("More teachers", key.GetAttribute("aria-label"));
            Assert.Empty(cut.FindAll(".asr"));
        });
    }

    // #9352 (owner 02.11): the bare cell «Практики» ended in «Ведучі → + Запросити викладача».
    [Fact]
    public void HostPractitionersCell_ABareLink_EndsInTheLeadersPage()
    {
        var cut = RenderFeed(FeedGroupPolicy.PractitionersId, FeedRole.Practitioners, PractitionerRow());

        cut.WaitForAssertion(() => Assert.EndsWith(FlowOS.Web.Settings.SettingsDeepLinks.LeadersRoute, Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Empty(cut.FindAll(".fd"));
    }

    // #9444 (owner 03.11): a teacher's requests live in «Ведучі → Запити від викладачів»; the bare cell `collaboration-requests` ends there. A link that names a request (`?item=`) still opens it here.
    [Fact]
    public void CollaborationRequestsCell_ABareLink_EndsInTheLeadersPage()
    {
        var cut = RenderFeed(FeedGroupPolicy.CollaborationRequestsId, FeedRole.CollaborationRequests, RequestRow());

        cut.WaitForAssertion(() => Assert.EndsWith(FlowOS.Web.Settings.SettingsDeepLinks.LeadersRoute, Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Empty(cut.FindAll(".fd"));
    }

    [Fact]
    public void RequestsCell_WithRows_OffersFindSpaceRow()
    {
        var cut = RenderFeed(FeedGroupPolicy.StudioRelationsId, FeedRole.CollaborationRequests, RequestRow());

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find(".fd"));
            var key = cut.Find($"a.fha-cell[href='{RoleBasedFeedAssistProvider.Routes.FindSpace}']");
            Assert.Contains("Join a studio", key.GetAttribute("aria-label"));
            Assert.Empty(cut.FindAll(".asr"));
        });
    }

    [Fact]
    public void HostPractitionersCell_WhenEmpty_DoesNotDuplicateTheProvidersCard()
    {
        var cut = RenderFeed(FeedGroupPolicy.PractitionersId, FeedRole.Practitioners);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty, .fd-ct")));
        Assert.Empty(cut.FindAll($"a.fha-cell[href='{RoleBasedFeedAssistProvider.Routes.StudioDisciplines}']"));
    }

    private sealed class SingleCellStore(string groupId, FeedRole role, IReadOnlyList<IEventFeedItem> rows) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var slots = new FeedGroup(FeedGroupPolicy.SlotsId, "Feed.GroupSlots", AllowsCreate: false, FeedRole.Slots,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]));
            var cell = new FeedGroup(groupId, "Feed.GroupPractitioners", AllowsCreate: false, role,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. rows]));
            return Task.FromResult<IReadOnlyList<FeedGroup>>([slots, cell]);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }
}
