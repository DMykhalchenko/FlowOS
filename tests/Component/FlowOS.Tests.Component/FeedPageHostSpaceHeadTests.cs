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
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8326 (board Main «Розклад студії», DeskSpace) — the Host's «Розклад» is the cell `studio`, not `schedule`, and the space's three tabs
// «Оплати · Розклад · Абонементи» used to look for `schedule` only, so a Host opened the cell under a bare title with no space chip and no tabs.
// The cell opens with ONE create row; the import of a schedule is not a second row (D52-R6).
public sealed class FeedPageHostSpaceHeadTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public FeedPageHostSpaceHeadTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudioCell()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.StudioId}");
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void HostStudioCell_ShowsTheSpacesThreeTabs_WithRozkladActive()
    {
        var cut = RenderStudioCell();

        cut.WaitForAssertion(() =>
        {
            var tabs = cut.FindAll(".me-space-head .fgb-tab");
            Assert.Equal(3, tabs.Count);
            Assert.Equal(["Payments", "Schedule", "Memberships"], tabs.Select(t => t.TextContent.Trim()).ToArray());
            Assert.Equal("page", tabs[1].GetAttribute("aria-current"));
        }, Wait);
    }

    [Fact]
    public void HostStudioCell_OpensWithOneCreateRow_AndNoImportRow()
    {
        var cut = RenderStudioCell();

        cut.WaitForAssertion(() =>
        {
            var create = Assert.Single(cut.FindAll("a.asr"), a => a.GetAttribute("href")!.StartsWith("/admin/schedule/new", StringComparison.Ordinal) || a.GetAttribute("href")!.Contains("/new", StringComparison.Ordinal));
            Assert.Contains("Create a class", create.TextContent);
        }, Wait);
        Assert.DoesNotContain(cut.FindAll("a"), a => a.GetAttribute("href") == "/admin/schedule/import");
    }

    [Fact]
    public void TheCreateRow_IsDroppedFromTheDesktop_WhereTheHeadCarriesTheKey()
    {
        var cut = RenderStudioCell();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".me-create-row--phone")), Wait);
        Assert.Single(cut.FindAll(".me-space-head a.me-space-add"));
    }

    private static ClaimsPrincipal StudioOwner() => new(new ClaimsIdentity(
    [
        new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        new Claim(ClaimTypes.Role, FlowOSRoles.Host),
    ], "test"));

    // The cells FeedGroupPolicy.Resolve gives a Host, each empty — only the real policy answers which cells a space's strip holds.
    private sealed class PolicyFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>(
            [
                .. FeedGroupPolicy.Resolve(roles).Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]))),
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
