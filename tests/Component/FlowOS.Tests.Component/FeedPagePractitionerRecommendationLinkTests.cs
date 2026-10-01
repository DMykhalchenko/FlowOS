// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Relationships;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6780 — a studio host's recommendation notification links to `/me/feed?group=practitioners&item=<practitioner>&
// recommendation=<id>`: «Практики» opens that person's sheet as the studio viewer, carrying the recommendation id.
public sealed class FeedPagePractitionerRecommendationLinkTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly Guid PractitionerActor = Guid.NewGuid();

    public FeedPagePractitionerRecommendationLinkTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        JSInterop.SetupModule($"./js/flow-ring.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static PractitionerFeedItemDto Row(Guid actorId) => new(
        actorId, "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: Guid.NewGuid(), CollaborationStatus: null);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url, params PractitionerFeedItemDto[] rows)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PractitionersFeedStore(rows));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddScoped<ICollaborationRecommendationClient>(_ => new FoundClient());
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
    public void TheLink_OpensThatPractitionersSheet_CarryingTheRecommendation()
    {
        var recommendation = Guid.NewGuid();

        var cut = RenderFeed(
            $"/me/feed?group={FeedGroupPolicy.PractitionersId}&item={PractitionerActor}&recommendation={recommendation}",
            Row(Guid.NewGuid()), Row(PractitionerActor));

        cut.WaitForAssertion(() =>
        {
            var sheet = Assert.Single(cut.FindComponents<PractitionerDetail>()).Instance;
            Assert.Equal(PractitionerActor, sheet.Practitioner.ActorId);
            Assert.Equal(recommendation, sheet.RecommendationId);
            Assert.True(sheet.StudioTenantId.HasValue);
        });
    }

    [Fact]
    public void ALinkWithoutARecommendation_OpensTheSheet_AndCarriesNone()
    {
        var cut = RenderFeed(
            $"/me/feed?group={FeedGroupPolicy.PractitionersId}&item={PractitionerActor}", Row(PractitionerActor));

        cut.WaitForAssertion(() => Assert.Null(Assert.Single(cut.FindComponents<PractitionerDetail>()).Instance.RecommendationId));
    }

    [Fact]
    public void ALinkNamingAPractitionerTheCellDoesNotHold_OpensNothing()
    {
        var cut = RenderFeed(
            $"/me/feed?group={FeedGroupPolicy.PractitionersId}&item={Guid.NewGuid()}&recommendation={Guid.NewGuid()}",
            Row(PractitionerActor));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".fd")));
        Assert.Empty(cut.FindComponents<PractitionerDetail>());
    }

    private sealed class FoundClient : ICollaborationRecommendationClient
    {
        public Task<RecommendationViewerState> GetViewerStateAsync(PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken)
            => Task.FromResult(RecommendationViewerState.Empty);

        public Task RecommendAsync(PlatformActorId recommender, RecommendationDirection direction, PlatformActorId practitioner,
            TenantId studio, string? note, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<RecipientRecommendation?> GetForRecipientAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<RecipientRecommendation?>(null);

        public Task DismissAsync(CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class PractitionersFeedStore(IReadOnlyList<PractitionerFeedItemDto> rows) : IActiveFeedStore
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
            var practitioners = new FeedGroup(FeedGroupPolicy.PractitionersId, "Feed.GroupPractitioners", AllowsCreate: false,
                FeedRole.Practitioners, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. rows]));
            return Task.FromResult<IReadOnlyList<FeedGroup>>([slots, practitioners]);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }
}
