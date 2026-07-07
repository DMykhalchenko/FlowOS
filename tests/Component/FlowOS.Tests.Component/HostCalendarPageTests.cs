using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Component;

// The practitioner calendar is now a thin host over the shared FlowCalendar month grid: it resolves the
// tenant and hands a tenant-scoped LoadItems delegate to the grid, which owns rendering and the
// role-specific create assist (component-canon §5).
public sealed class HostCalendarPageTests : FlowOSTestContext
{
    private readonly FakeTenantFeedStore _store = new();

    public HostCalendarPageTests()
    {
        Services.RemoveAll<IActiveFeedStore>();
        Services.AddSingleton<IActiveFeedStore>(_store);
    }

    [Fact]
    public void ResolvedTenant_RendersMonthGrid_WithVenuesLink()
    {
        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-grid")));
        Assert.NotEmpty(cut.FindAll(".hcal-nav-link"));
        Assert.Empty(cut.FindAll(".hcal-msg"));
    }

    [Fact]
    public async Task ResolvedTenant_DayMenu_OffersCreateAssist()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        _store.Items = [MakeItem(today)];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-cell--today")));
        await cut.Find(".fcal-cell--today").ClickAsync(new());

        cut.WaitForAssertion(() =>
            Assert.Equal("Create a class", cut.Find(".fcal-assist .fcal-type-name").TextContent));
    }

    [Fact]
    public void MissingTenant_ShowsLoadError_NotTheGrid()
    {
        var cut = RenderPageWithoutTenant();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hcal-msg")));
        Assert.Empty(cut.FindAll(".fcal-grid"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId) =>
        RenderWith(BuildUser(tenantId));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPageWithoutTenant() =>
        RenderWith(BuildUserWithoutTenant());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(ClaimsPrincipal user)
    {
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<HostCalendarPage>());
    }

    private static ClaimsPrincipal BuildUser(Guid tenantId) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));

    private static ClaimsPrincipal BuildUserWithoutTenant() =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host)
        ], "test"));

    private static TestCalItem MakeItem(DateOnly date)
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 10, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), "Studio class", start, start.AddHours(1), "Studio");
    }

    private sealed class FakeTenantFeedStore : IActiveFeedStore
    {
        public IReadOnlyList<IEventFeedItem> Items { get; set; } = [];

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => (_, _) => Task.FromResult(Items);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetTenantLoader(TenantId tenantId)
            => (_, _) => Task.FromResult(Items);

        public IReadOnlyList<FeedGroup> GetGroups(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => [];
    }

    private sealed record TestCalItem(
        Guid Id, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string StudioName)
        : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
        int IEventFeedItem.CapacityTotal => 0;
        int? IEventFeedItem.CapacityBooked => null;
        Guid? IEventFeedItem.BookingId => null;
    }
}
