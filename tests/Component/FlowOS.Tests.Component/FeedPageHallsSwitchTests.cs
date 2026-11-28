// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Leasing;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7360 slice 2 — «Заняття · Зали» in the space's «Розклад» (D16-R1, owner Q1/Q2, 2026-10-18): a separate two-option switch above the cell body, present
// only in the studio cell of a space with at least one hall; «Зали» replaces the cell body and takes the three sub-views «Відкриті · Чернетки · Усі» with it.
public sealed class FeedPageHallsSwitchTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly DateOnly Monday = new(2026, 10, 19);

    public FeedPageHallsSwitchTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();

        // The ring on top of the feed attaches its gesture module on first render; the shared default leaves that call without a result.
        var flowRing = JSInterop.SetupModule($"./js/flow-ring.js?v={AssetVersion.Current}");
        flowRing.SetupVoid("attach", _ => true).SetVoidResult();
        flowRing.SetupVoid("detach", _ => true).SetVoidResult();
    }

    private static SpaceHallsOverview OneHall() => new(
        [Monday],
        [new SpaceHall(Guid.NewGuid(), "Light hall", 14, true, 30_000, 40_000, [new HallStripDay(Monday, [.. Enumerable.Repeat(HallCell.Free, 15)], 15)])]);

    [Fact]
    public void ASpaceWithHalls_GetsTheSwitch_AboveTheThreeSubViews()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient(OneHall()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-halls-switch .seg-item").Count));
        Assert.Equal(["Classes", "Halls"], cut.FindAll(".me-halls-switch .seg-item").Select(e => e.TextContent.Trim()));
        Assert.Equal(["Open", "Drafts", "All classes"], cut.Options("view"));
        Assert.Empty(cut.FindAll(".sh"));
    }

    [Fact]
    public void ChoosingHalls_ReplacesTheCellBody_AndTakesTheSubViewsWithIt()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient(OneHall()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-halls-switch .seg-item").Count));

        cut.FindAll(".me-halls-switch .seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-strip")));
        Assert.False(cut.Offers("view"));
        Assert.Equal("true", cut.FindAll(".me-halls-switch .seg-item")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void ChoosingClassesAgain_BringsTheSubViewsBack()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient(OneHall()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-halls-switch .seg-item").Count));
        cut.FindAll(".me-halls-switch .seg-item")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-strip")));

        cut.FindAll(".me-halls-switch .seg-item")[0].Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sh")));
        Assert.Equal(3, cut.Options("view").Length);
    }

    [Fact]
    public void ASpaceWithNoHall_HasNoSwitch_AtAll()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.Options("view").Length));
        Assert.Empty(cut.FindAll(".me-halls-switch"));
    }

    [Fact]
    public void AFailedHallCheck_LeavesTheCellAsItWas_WithoutTheSwitch()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient(OneHall()) { Failure = new InvalidOperationException("boom") });

        cut.WaitForAssertion(() => Assert.Equal(3, cut.Options("view").Length));
        Assert.Empty(cut.FindAll(".me-halls-switch"));
    }

    // #7360 (review) — the gate is keyed to the ACTIVE tenant: the halls check is asked about the space in the claim, not a hardcoded or
    // stale one, so a stale answer from another space can never light the switch.
    [Fact]
    public void TheHallsGate_IsAskedAboutTheActiveTenant()
    {
        var halls = new FakeSpaceHallsClient(OneHall());
        var cut = RenderFeed(FlowOSRoles.Host, halls);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-halls-switch .seg-item").Count));
        Assert.Equal(new TenantId(TenantGuid), halls.HasHallsAskedFor);
    }

    [Fact]
    public void ATeachersSchedule_IsNotTheStudioCell_AndHasNoSwitch()
    {
        var cut = RenderFeed(FlowOSRoles.Teacher, new FakeSpaceHallsClient(OneHall()));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.Options("view").Length));
        Assert.Empty(cut.FindAll(".me-halls-switch"));
    }

    // #11641 — the menu's «Запити на оренду» is a link that opens «Зали»; choosing «Заняття» spends it, so the same link works again.
    [Fact]
    public void ALinkToHalls_OpensThem_AndChoosingClassesTakesTheViewOutOfTheAddress()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient(OneHall()), "&view=halls");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-strip")));

        cut.FindAll(".me-halls-switch .seg-item")[0].Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sh")));
        Assert.DoesNotContain("view=halls", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void ALinkToAClassView_OpensClasses_NotHalls()
    {
        var cut = RenderFeed(FlowOSRoles.Host, new FakeSpaceHallsClient(OneHall()), "&view=all");

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-halls-switch .seg-item").Count));
        Assert.Empty(cut.FindAll(".sh"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string role, FakeSpaceHallsClient halls, string query = "")
    {
        Services.AddSingleton<ISpaceHallsClient>(halls);
        Services.AddScoped<IActiveFeedStore>(_ => new OneCellFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, role),
        ], "test"));

        var cell = role == FlowOSRoles.Host ? FeedGroupPolicy.StudioId : FeedGroupPolicy.ScheduleId;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={cell}{query}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    // «Розклад» as the store gives it: the Host's `studio` cell or the Teacher's `schedule`, each with the three class sub-views.
    private sealed class OneCellFeedStore : IActiveFeedStore
    {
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

            IReadOnlyList<IEventFeedItem> none = [];
            FeedGroup open = new(id, "Feed.ViewClassesOpen", true, openRole, (_, _) => Task.FromResult(none), ViewId: FeedGroupPolicy.ViewOpen);
            FeedGroup drafts = new(id, "Feed.ViewClassesDrafts", false, FeedRole.Slots, (_, _) => Task.FromResult(none), ViewId: FeedGroupPolicy.ViewDrafts);
            FeedGroup all = new(id, "Feed.ViewClassesAll", false, FeedRole.Slots, (_, _) => Task.FromResult(none), ViewId: FeedGroupPolicy.ViewAll);
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                open with { LabelKey = "Feed.GroupStudio", ViewId = null, SubViews = [open, drafts, all] },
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
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
