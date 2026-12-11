using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Shop;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Feed;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// D52-X38 (#11456, part 2) — no screen hides its main action when a list has no items. A board draws a screen with its list full, so the key that lives INSIDE a list
// goes with the last row; each fact below renders a screen of docs/ui/redesign/empty-states-audit.md («Code side») with nothing in it and asks for the key.
// The screens that already carry the same fact are not repeated: EventOwnerViewTests (#11447), InstructorsSettingsBodyTests, MembershipPlansSettingsBodyTests,
// TeacherStudentsPageTests, VenuesPageTests, FlowCalendarTests (head key and dock), InboxSplitPagesTests, ContentPagesSettingsBodyTests (teacher),
// FeedPageStudioBusinessCellsTests (Memberships), FeedPagePaymentsTests and EventDetailPageTests (the conduct step with an empty roster).
public sealed class EmptyStateMainActionFenceTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public EmptyStateMainActionFenceTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        var sheetFocus = JSInterop.SetupModule($"./js/sheet-focus.js?v={AssetVersion.Current}");
        sheetFocus.SetupVoid("attach", _ => true).SetVoidResult();
        sheetFocus.SetupVoid("detach", _ => true).SetVoidResult();
        var sheetSwipe = JSInterop.SetupModule($"./js/sheet-swipe.js?v={AssetVersion.Current}");
        sheetSwipe.SetupVoid("attach", _ => true).SetVoidResult();
        sheetSwipe.SetupVoid("detach", _ => true).SetVoidResult();
    }

    // The create key of a feed group is a PAGE ACTION (the dock's «Дії» column and the head's round key), registered whatever the cell holds. A cell with no rows is where a key tied to a row would go missing.
    [Theory]
    [InlineData(FeedGroupPolicy.ClientsId, true, null)]
    [InlineData(FeedGroupPolicy.OrdersId, true, "/admin/shop/orders/new")]
    [InlineData(FeedGroupPolicy.HostLeasesId, true, "/practitioner/host-leases/new")]
    [InlineData(FeedGroupPolicy.StudioId, true, EventCreateRoute.Studio)]
    [InlineData(FeedGroupPolicy.ScheduleId, false, EventCreateRoute.Studio)]   // #10828 7f-3a — a teacher with no studio creates in the wizard too
    [InlineData(FeedGroupPolicy.NewStudentsId, false, "/practitioner/students?add=true")]
    public void AFeedGroupWithNoRows_StillRegistersItsCreateKey(string groupId, bool studioOwner, string? expectedHref)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyPolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={groupId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(studioOwner ? StudioOwner() : TeacherWithoutStudio())))
            .AddChildContent<FeedPage>());

        var state = Services.GetRequiredService<ShellActionsState>();
        cut.WaitForAssertion(() => Assert.Contains(state.Current?.Actions ?? [], a => a.Create), Wait);
        var create = state.Current!.Actions.First(a => a.Create);
        if (expectedHref is null)
            Assert.True(create.OnClick.HasDelegate);
        else
            Assert.Equal(expectedHref, create.Href);
        Assert.Empty(cut.FindAll(".fd-item"));
    }

    // «+ Додати товар» stands in the header of the «Товари» section, beside the count — not on a product row and not under the list.
    [Fact]
    public void ShopWithNoProductsAndNoOrders_StillDrawsTheAddProductKeyInTheSectionHeader()
    {
        var shop = Substitute.For<IShopAdminClient>();
        shop.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        shop.GetOrdersInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);
        shop.GetAllProductsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);
        var payments = Substitute.For<IShopOrderCheckoutClient>();
        payments.GetPaidOrderIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        Services.AddSingleton(shop);
        Services.AddSingleton(payments);

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", TenantGuid.ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ProductListPage>());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[aria-busy]")), Wait);
        var add = Assert.Single(cut.FindAll("a.shp-add"));
        Assert.Equal("/admin/shop/products/new", add.GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid=shop-product]"));
        Assert.Empty(cut.FindAll("[data-testid=shop-order]"));
    }

    // The studio's pages: the add row stands above the list and is drawn before the list has loaded, so a space with no pages still has it (the teacher's own list is ContentPagesSettingsBodyTests).
    [Fact]
    public void StudioContentPagesWithNoPages_StillDrawTheAddRow()
    {
        var tenant = new TenantId(TenantGuid);
        var studio = Substitute.For<IContentAdminClient>();
        studio.GetAllPagesAsync(tenant, Arg.Any<CancellationToken>()).Returns([]);
        Services.AddSingleton(studio);
        Services.AddSingleton(Substitute.For<IPlatformContentAdminClient>());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ContentPagesSettingsBody>(child => child
                .Add(b => b.Studio, true)
                .Add(b => b.Tenant, tenant)));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[aria-busy]"));
            Assert.Contains("/admin/content/new", cut.FindAll("a.asr").Select(a => a.GetAttribute("href")));
            Assert.Empty(cut.FindAll(".cps-list"));
        }, Wait);
    }

    private static ClaimsPrincipal StudioOwner() => new(new ClaimsIdentity(
    [
        new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
        new Claim(ClaimTypes.Role, FlowOSRoles.Host),
    ], "test"));

    private static ClaimsPrincipal TeacherWithoutStudio() => new(new ClaimsIdentity(
    [
        new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
    ], "test"));

    // Binds exactly the cells FeedGroupPolicy.Resolve gives the requested roles, each with no rows.
    private sealed class EmptyPolicyFeedStore : IActiveFeedStore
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

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
