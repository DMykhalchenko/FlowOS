using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Shop;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2512 — «Товари», the folded /admin/shop/products screen. The cell with NO time: rows show no clock,
// attention (out of stock / withdrawn) orders them, and the row's next-move is the edit form.
public sealed class FeedPageProductsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageProductsTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    // The heart of this fold: a product has no timestamp, so the row must not print one.
    [Fact]
    public void ProductsCell_RowsShowNoTime_BecauseAProductHasNone()
    {
        var cut = RenderFeed(new ProductsOnlyFeedStore([Item("Studio T-shirt", stock: 5)]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        Assert.Empty(cut.FindAll(".fc-rtime"));
        Assert.Empty(cut.FindAll(".fc-rwhen"));
    }

    // With no time to order by, ATTENTION orders the cell: what the operator has yet to deal with leads.
    [Fact]
    public void ProductsCell_OutOfStockAndWithdrawnSitAboveZaraz_HealthyStockBelow()
    {
        var healthy = Item("Aroma candle", stock: 12);
        var outOfStock = Item("Studio T-shirt", stock: 0);
        var withdrawn = Item("Zen mug", stock: 4, isAvailable: false);

        var cut = RenderFeed(new ProductsOnlyFeedStore([healthy, outOfStock, withdrawn]));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));
        var rows = cut.FindAll(".fd .fd-item");

        // Both attention rows lead — alphabetical within the half — and the healthy one is the boundary.
        Assert.Contains("Studio T-shirt", rows[0].TextContent);
        Assert.Contains("Zen mug", rows[1].TextContent);
        Assert.Contains("Aroma candle", rows[2].TextContent);
        Assert.Equal("true", rows[2].GetAttribute("data-fd-now"));
    }

    [Fact]
    public void ProductsCell_RowOpensTheEditForm_TheInspectorsOnlyAction()
    {
        var product = Item("Studio T-shirt", stock: 5);
        var cut = RenderFeed(new ProductsOnlyFeedStore([product]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        cut.Find(".fc-card").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith($"/admin/shop/products/{product.Product.Id}/edit", nav.Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void ProductsCell_CreateTrigger_StaysReachable_WhenTheCatalogueIsEmpty()
    {
        var cut = RenderFeed(new ProductsOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Equal("/admin/shop/products/new", cut.Find(".fd-ct a.asr").GetAttribute("href"));
        Assert.Contains("No products yet", cut.Find(".fd-empty-msg").TextContent);
    }

    // #4799/component-canon §4b made a Detail hint mandatory for a create trigger not self-evident
    // from icon+title alone. #6271/#6272 (epic #6263) narrowed that rule: rung 1 of the "where a hint
    // goes when it leaves the row" ladder deletes a hint that restates the title outright, which
    // «Додати товар до магазину» did against «Додати товар» — this is the #4799 exemption applied,
    // not a relaxation of it. No Detail renders here any more.
    [Fact]
    public void ProductsCell_CreateTrigger_CarriesNoHint()
    {
        var cut = RenderFeed(new ProductsOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Empty(cut.FindAll(".fd-ct .asr-detail"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(ProductsOnlyFeedStore store)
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

    private static ProductFeedItem Item(string name, int stock, bool isAvailable = true) =>
        new(new ProductDto(Guid.NewGuid(), name, "Merch", 30000, stock, isAvailable, null),
            isAvailable ? (stock > 0 ? $"{stock} in stock" : "Out of stock") : "Withdrawn");

    private sealed class ProductsOnlyFeedStore(IReadOnlyList<ProductFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.ProductsId, "Feed.GroupProducts", AllowsCreate: false, FeedRole.Products,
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
        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
