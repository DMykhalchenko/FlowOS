using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// DEC-296 item 4 (#7540) — a suspended space's owner may look at a fixed set of pages and write nothing;
// a deactivated space stays cut whole.
public sealed class TenantSuspensionMiddlewareTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static (DefaultHttpContext Context, ITenantStatusQuery Query) Request(
        string method, string path, TenantStatus status, string accept = "text/html", string? queryString = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        if (queryString is not null)
            context.Request.QueryString = new QueryString(queryString);
        context.Request.Headers.Accept = accept;
        context.Response.Body = new MemoryStream();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("tenant_id", Tenant.Value.ToString())], "test"));

        var query = Substitute.For<ITenantStatusQuery>();
        query.GetStatusAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns((TenantStatus?)status);
        return (context, query);
    }

    private static async Task<bool> PassesThrough(DefaultHttpContext context, ITenantStatusQuery query)
    {
        var reached = false;
        await new TenantSuspensionMiddleware(_ => { reached = true; return Task.CompletedTask; })
            .InvokeAsync(context, query);
        return reached;
    }

    [Theory]
    [InlineData("/admin/schedule")]
    [InlineData("/admin/schedule/")]
    [InlineData("/admin/crm")]
    [InlineData("/admin/payments")]
    [InlineData("/me/history")]
    [InlineData("/ADMIN/Schedule")]
    [InlineData("/admin/crm/4f1c2a90-3b7e-4c1d-9a55-0d6e8b7c1f22")]
    public async Task Suspended_GetOfTheFixedSet_PassesThrough(string path)
    {
        var (context, query) = Request("GET", path, TenantStatus.Suspended);

        Assert.True(await PassesThrough(context, query));
    }

    // The list routes are redirects into /me/feed (#2473); the cells they land on are the read.
    [Theory]
    [InlineData("")]
    [InlineData("?group=studio&view=all")]
    [InlineData("?group=clients")]
    [InlineData("?group=clients&client=c1")]
    [InlineData("?group=payments")]
    public async Task Suspended_GetOfTheReadOnlyFeedCells_PassesThrough(string query)
    {
        var (context, queryService) = Request("GET", "/me/feed", TenantStatus.Suspended, queryString: query);

        Assert.True(await PassesThrough(context, queryService));
    }

    [Theory]
    [InlineData("?group=products")]
    [InlineData("?group=memberships")]
    [InlineData("?group=orders")]
    public async Task Suspended_GetOfAnyOtherFeedGroup_IsStillRedirected(string query)
    {
        var (context, queryService) = Request("GET", "/me/feed", TenantStatus.Suspended, queryString: query);

        Assert.False(await PassesThrough(context, queryService));
        Assert.Equal("/account/tenant-unavailable?state=suspended", context.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task Suspended_PostToTheFeed_IsRefused()
    {
        var (context, query) = Request("POST", "/me/feed", TenantStatus.Suspended, accept: "application/json", queryString: "?group=studio");

        Assert.False(await PassesThrough(context, query));
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Suspended_HeadOfTheFixedSet_PassesThrough()
    {
        var (context, query) = Request("HEAD", "/admin/payments", TenantStatus.Suspended);

        Assert.True(await PassesThrough(context, query));
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task Suspended_AnyWriteToTheFixedSet_IsRefused(string method)
    {
        var (context, query) = Request(method, "/admin/schedule", TenantStatus.Suspended, accept: "application/json");

        Assert.False(await PassesThrough(context, query));
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("/admin/schedule/new")]
    [InlineData("/admin/schedule/import")]
    [InlineData("/admin/schedule/4f1c2a90-3b7e-4c1d-9a55-0d6e8b7c1f22/edit")]
    [InlineData("/admin/payments/checkout")]
    [InlineData("/admin/crm/new")]
    [InlineData("/admin/settings")]
    [InlineData("/me/notifications")]
    public async Task Suspended_GetOutsideTheFixedSet_IsStillRedirected(string path)
    {
        var (context, query) = Request("GET", path, TenantStatus.Suspended);

        Assert.False(await PassesThrough(context, query));
        Assert.Equal("/account/tenant-unavailable?state=suspended", context.Response.Headers.Location.ToString());
    }

    // The circuit loads a feed cell's rows; what a click may do inside it is the hub filter's refusal.
    [Theory]
    [InlineData("POST", "/_blazor/negotiate")]
    [InlineData("GET", "/_blazor")]
    public async Task Suspended_TheBlazorCircuit_PassesThrough(string method, string path)
    {
        var (context, query) = Request(method, path, TenantStatus.Suspended, accept: "*/*");

        Assert.True(await PassesThrough(context, query));
    }

    [Fact]
    public async Task Deactivated_TheBlazorCircuit_IsStillRefused()
    {
        var (context, query) = Request("POST", "/_blazor/negotiate", TenantStatus.Deactivated, accept: "*/*");

        Assert.False(await PassesThrough(context, query));
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Suspended_TheTariffPage_PassesThrough()
    {
        var (context, query) = Request("GET", "/admin/settings/billing/plans", TenantStatus.Suspended);

        Assert.True(await PassesThrough(context, query));
    }

    [Theory]
    [InlineData("/admin/schedule")]
    [InlineData("/admin/payments")]
    public async Task Deactivated_GetOfTheFixedSet_IsStillRedirected(string path)
    {
        var (context, query) = Request("GET", path, TenantStatus.Deactivated);

        Assert.False(await PassesThrough(context, query));
        Assert.Equal("/account/tenant-unavailable?state=suspended", context.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task Active_Tenant_PassesEverything()
    {
        var (context, query) = Request("POST", "/admin/schedule", TenantStatus.Active, accept: "application/json");

        Assert.True(await PassesThrough(context, query));
    }

    [Fact]
    public async Task TheUnavailablePage_IsNeverCut()
    {
        var (context, query) = Request("GET", "/account/tenant-unavailable", TenantStatus.Suspended);

        Assert.True(await PassesThrough(context, query));
    }
}
