// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using Bunit.TestDoubles;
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

    // The sheet behind the key is part of the host's wiring: deleting the `?seek=` block, the flag, the facet or the cell check must turn one of these red.
    [Fact]
    public void SeekRequest_OpensTheSheetInPlace_ForAStudentWithTheFlagOn()
    {
        var cut = RenderWithSheetServices(host: false, teacher: false, "&seek=request", FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='seek-request-form']")));
    }

    [Fact]
    public void SeekRequest_DrawsNoSheet_WithTheFlagOff()
    {
        var off = RenderWithSheetServices(host: false, teacher: false, "&seek=request");
        off.WaitForAssertion(() => Assert.NotEmpty(off.FindAll(".fha-cell")));
        Assert.Empty(off.FindAll("[data-testid='seek-request-form']"));
    }

    [Fact]
    public void SeekRequest_DrawsNoSheet_ForAHost_EvenWithTheFlagOn()
    {
        var cut = RenderWithSheetServices(host: true, teacher: false, "&seek=request", FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fha-cell")));
        Assert.Empty(cut.FindAll("[data-testid='seek-request-form']"));
    }

    [Fact]
    public void SeekRequest_DrawsNoSheet_OnAnotherCell()
    {
        var cut = RenderSheetOn(FeedGroupPolicy.StudioId, false, false, "&seek=request", [FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pill[data-category='view'], .fd-empty-msg, .fd-item")));
        Assert.Empty(cut.FindAll("[data-testid='seek-request-form']"));
    }

    [Fact]
    public void ATeacherOnActual_GetsTheHallKey_AndNoStudentKey()
    {
        var key = RenderWithSheetServices(host: false, teacher: true, "", FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall);
        key.WaitForAssertion(() => Assert.NotEmpty(key.FindAll(".fha-cell")));
        Assert.Single(key.FindAll("a.fha-cell[href*='seek=hall']"));
        Assert.Empty(key.FindAll("a.fha-cell[href*='seek=request']"));
    }

    [Fact]
    public void SeekHall_OpensTheHallSheet_ForATeacher_AndNotForAStudent()
    {
        var teacher = RenderWithSheetServices(host: false, teacher: true, "&seek=hall", FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall);
        teacher.WaitForAssertion(() => Assert.NotEmpty(teacher.FindAll("[data-testid='hall-seek-open'], [data-testid='hall-seek-form']")));
    }

    [Fact]
    public void SeekHall_DrawsNoSheet_ForAStudent()
    {
        var student = RenderWithSheetServices(host: false, teacher: false, "&seek=hall", FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall);
        student.WaitForAssertion(() => Assert.NotEmpty(student.FindAll(".fha-cell")));
        Assert.Empty(student.FindAll("[data-testid='hall-seek-open'], [data-testid='hall-seek-form']"));
    }

    // Closing the sheet drops `?seek=` from the address and REPLACES the history entry, so «back» does not bring the sheet up again.
    [Theory]
    [InlineData(false, "request", "seek-request-form")]
    [InlineData(true, "hall", "hall-seek-open")]
    public void ClosingTheSheet_RemovesTheSeekParameter_ReplacesTheEntry_AndKeepsTheCell(bool teacher, string kind, string openTestId)
    {
        var flag = teacher ? FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall : FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek;
        var cut = RenderWithSheetServices(host: false, teacher: teacher, $"&seek={kind}", flag);
        var nav = (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='{openTestId}'], [data-testid='hall-seek-form']")));
        var before = nav.History.Count;

        cut.Find(".fsh-scrim").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll($"[data-testid='{openTestId}'], [data-testid='hall-seek-form']")));
        Assert.DoesNotContain("seek=", nav.Uri, StringComparison.Ordinal);
        Assert.Contains("group=" + FeedGroupPolicy.ActualId, nav.Uri, StringComparison.Ordinal);
        Assert.Equal(before, nav.History.Count);
        Assert.True(nav.History.First().Options.ReplaceHistoryEntry);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWithSheetServices(
        bool host, bool teacher, string query, params FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag[] flags)
        => RenderSheetOn(FeedGroupPolicy.ActualId, host, teacher, query, flags);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSheetOn(
        string cell, bool host, bool teacher, string query, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag[] flags)
    {
        Services.AddSingleton<FlowOS.Web.Relationships.ISeekFormClient>(new GeneralOnlySeekClient());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Leasing.IHallSeekClient>());
        Services.AddSingleton(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(
            """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [], "districts": [] } ] }""") as FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        return RenderFeed(cell, host, teacher: teacher, query: query, flags: flags);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string cell, bool host, bool blankStudent = false, bool teacher = false, string query = "", params FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag[] flags)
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

        if (teacher)
        {
            claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Teacher));
            ViewAs(FlowOS.Web.Components.AppFacet.Teacher);
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Services.AddSingleton(new FlowOS.Web.LiveSignals.CircuitLiveSignals(
            LiveBroker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user))),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.CircuitLiveSignals>.Instance));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={cell}{query}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private sealed class GeneralOnlySeekClient : FlowOS.Web.Relationships.ISeekFormClient
    {
        public Task<FlowOS.Web.Relationships.SeekFormTarget?> FindSpaceAsync(string slug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.Relationships.SeekFormTarget?>(null);

        public Task<FlowOS.Web.Relationships.SeekFormTarget?> FindTeacherAsync(string slug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.Relationships.SeekFormTarget?>(null);

        public FlowOS.Web.Relationships.SeekFormTarget General() => new(
            FlowOS.Web.Relationships.SeekTargetKind.General, string.Empty, string.Empty, null, null, null, null, null,
            [new FlowOS.Web.Relationships.SeekDisciplineChip("Hatha", "Hatha")]);

        public Task<Guid> SendAsync(PlatformActorId student, FlowOS.Web.Relationships.SeekFormTarget target, FlowOS.Web.Relationships.SeekFormState state, CancellationToken cancellationToken)
            => Task.FromResult(Guid.NewGuid());

        public Task<FlowOS.Web.Relationships.SeekFormSent?> GetSentAsync(PlatformActorId student, Guid requestId, FlowOS.Web.Relationships.SeekFormTarget target, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Relationships.SeekFormSent?>(null);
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
