using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Memberships;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6955 — the plan catalogue left the feed for «Простір → Абонементи». Every way in the old surface had still has to
// arrive: the retired route, the retired cell id, and the sub-view link (component-canon §6a-subview — an alias is permanent).
public sealed class MembershipPlansRedirectTests : FlowOSTestContext
{
    private const string Target = "/settings?active=membership-plans";

    public MembershipPlansRedirectTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void RetiredAdminRoute_RedirectsToTheSettingsCategory()
    {
        Render<MembershipPlansListPage>();

        Assert.EndsWith(Target, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/me/feed?group=membership-plans")]
    [InlineData("/me/feed?group=memberships&view=plans")]
    public void RetiredFeedLinks_RedirectToTheSettingsCategory(string url)
    {
        RenderFeed(url);

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith(Target, nav.Uri, StringComparison.Ordinal);
    }

    // The control: the cell itself is still a feed cell, so a plain link to it is NOT sent away.
    [Fact]
    public void TheMembershipsCellItself_StaysInTheFeed()
    {
        RenderFeed("/me/feed?group=memberships");

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.DoesNotContain("/settings", nav.Uri, StringComparison.Ordinal);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
        ], "test"));

        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private sealed class EmptyFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.MembershipsId, "Feed.GroupMemberships", AllowsCreate: false, FeedRole.Memberships,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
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
        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
