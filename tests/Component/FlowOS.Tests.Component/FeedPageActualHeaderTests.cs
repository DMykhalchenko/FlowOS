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
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications.ActionItems;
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

// D52-K1 (#9505, boards DeskActual, DeskActualEmpty, DeskActualSoon, DeskActualDark; owner 04.11) — a host's «Актуальне» header carries «Запросити викладача» among its pills (from 1024 px by CSS);
// it opens «Ведучі» with the invite search already open. Nobody else gets it, and no other cell does.
public sealed class FeedPageActualHeaderTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageActualHeaderTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void AHostOnActual_GetsTheInviteKey_ThatOpensLeadersWithTheSearchOpen()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, host: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        var pill = Assert.Single(cut.FindAll("a.fha-cell[href*='invite=1']"));
        Assert.Equal(FlowOS.Web.Settings.SettingsDeepLinks.LeadersInviteRoute, pill.GetAttribute("href"));
        Assert.Contains("invite=1", pill.GetAttribute("href"));
        Assert.Equal(3, cut.FindAll(".me-feed-head-acts .fha-cell").Count);
    }

    [Fact]
    public void ANonHostOnActual_DoesNotGetTheInviteKey()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, host: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        Assert.Empty(cut.FindAll("a.fha-cell[href*='invite=1']"));
    }

    [Fact]
    public void AnotherCell_DoesNotGetTheInviteKey_EvenForAHost()
    {
        var cut = RenderFeed(FeedGroupPolicy.StudioId, host: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pill[data-category='view'], .fd-empty-msg, .fd-item")));
        Assert.Empty(cut.FindAll("a.fha-cell[href*='invite=1']"));
    }

    // #6959 (owner, 04.11) — a student with no chosen disciplines is not held anywhere: the feed shows what is available, with no
    // detour through the settings and no empty state asking them to choose.
    [Fact]
    public void AStudentWithNoDisciplines_StaysOnTheFeed_WithNoPromptToChooseThem()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, host: false, blankStudent: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        Assert.EndsWith("/me/feed?group=" + FeedGroupPolicy.ActualId, Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Empty(cut.FindAll("a[href*='active=disciplines']"));
    }

    // #13127 (boards ActualActionsStudent, ActualActionsSpace, DeskActualActions*) — each facet's request key sits after «Знайти»; a role with no request gets none.
    [Fact]
    public void AStudentOnActual_GetsTheSeekKey_ThatOpensTheFormOnTheSamePage()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, host: false, flags: FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        var key = Assert.Single(cut.FindAll("a.fha-cell[href*='seek=request']"));
        Assert.StartsWith("/me/feed?", key.GetAttribute("href"));
        Assert.Empty(cut.FindAll("a.fha-cell[href='/admin/demand']"));
    }

    [Fact]
    public void AStudent_WithTheSeekFlagOff_GetsNoSeekKey()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, host: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        Assert.Empty(cut.FindAll("a.fha-cell[href*='seek=']"));
    }

    [Fact]
    public void AHostOnActual_GetsTheDemandKey_AndNoStudentSeekKey()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, host: true, flags: FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        Assert.Single(cut.FindAll("a.fha-cell[href='/admin/demand']"));
        Assert.Empty(cut.FindAll("a.fha-cell[href*='seek=']"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string cell, bool host, bool blankStudent = false, params FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag[] flags)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(flags));
        var actorId = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new CellStore(cell, []));
        Services.AddScoped<IActionItemsClient>(_ => new NoActionItems());
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient(blankStudent));

        List<Claim> claims = [new(FlowClaimTypes.PlatformActorId, actorId.ToString())];
        if (host)
        {
            claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()));
            claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Host));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Services.AddSingleton(new FlowOS.Web.LiveSignals.CircuitLiveSignals(
            LiveBroker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user))),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.CircuitLiveSignals>.Instance));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={cell}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private sealed class NoActionItems : IActionItemsClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>>([]);
        public Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ActionItemRow>>([]);

        public Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    // One empty cell of the requested id: the block's presence depends on WHICH cell is lit, not on what its rows are.
    private sealed class CellStore(string cellId, IReadOnlyList<IEventFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var role = cellId == FeedGroupPolicy.ActualId ? FeedRole.Student : FeedRole.Host;
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(cellId, "Feed.GroupStudio", false, role, (_, _) => Task.FromResult(items)),
            ]);
        }
    }

    private sealed class NullAssist : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient(bool blankStudent = false) : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(blankStudent
                ? new StudentProfileDto(Guid.NewGuid(), actorId.Value, "Test", "Active", [], false, null, new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero))
                : null);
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
