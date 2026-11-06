using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

public sealed class OutputCacheTenantIsolationTests(ShopGatingWebFactory factory) : IClassFixture<ShopGatingWebFactory>
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task CachedAuthenticatedRead_IsNeverServedToAnotherTenantOrToAnonymous()
    {
        factory.Entitlement.IsPro = true;
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var a = await client.SendAsync(Get(TenantA));
        var readsAfterA = factory.Entitlement.TenantReads;
        var b = await client.SendAsync(Get(TenantB));
        var readsAfterB = factory.Entitlement.TenantReads;
        var anonymous = await client.SendAsync(Get(null));

        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        Assert.True(readsAfterB > readsAfterA, "tenant B was answered from tenant A's cache entry");
        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
    }

    [Fact]
    public async Task CachedAuthenticatedRead_IsServedFromCacheToTheSameTenant_AndVariesByQuery()
    {
        factory.Entitlement.IsPro = true;
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        await client.SendAsync(Get(TenantA, "page=1&pageSize=20"));
        var afterFirst = factory.Entitlement.TenantReads;
        await client.SendAsync(Get(TenantA, "page=1&pageSize=20"));
        var afterRepeat = factory.Entitlement.TenantReads;
        await client.SendAsync(Get(TenantA, "page=2&pageSize=20"));
        var afterOtherPage = factory.Entitlement.TenantReads;

        Assert.Equal(afterFirst, afterRepeat);
        Assert.True(afterOtherPage > afterRepeat, "a different page was answered from the first page's entry");
    }

    private static HttpRequestMessage Get(Guid? tenant, string query = "page=1&pageSize=20")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/products?{query}");
        if (tenant is { } id)
        {
            request.Headers.Add(MediaTestAuthHandler.AuthHeader, "1");
            request.Headers.Add(MediaTestAuthHandler.TenantHeader, id.ToString());
        }
        return request;
    }
}
