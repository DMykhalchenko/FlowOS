// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Pentest A (#9891, OWASP A01) — a Host of studio B is refused the client records of studio A: the tenant is the principal's claim,
/// and every read or write of /clients/{id} resolves the client inside that tenant only.
/// </summary>
public sealed class ClientCrossTenantEndpointTests(CrmAuthWebFactory factory)
    : IClassFixture<CrmAuthWebFactory>
{
    private static readonly Guid UserA = Guid.Parse("98910000-0000-4000-8000-0000000000a2");
    private static readonly Guid UserB = Guid.Parse("98910000-0000-4000-8000-0000000000b2");
    private static readonly Guid TenantA = Guid.Parse("98910000-0000-4000-8000-0000000000ab");
    private static readonly Guid TenantB = Guid.Parse("98910000-0000-4000-8000-0000000000bc");

    private readonly CrmAuthWebFactory _factory = factory.ResetPlatformStore();

    [Fact]
    public async Task TheOwnerOfTheClient_ReadsIt()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateClientAsync(a, "owner-read@example.test");

        var response = await a.GetAsync($"/clients/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AHostOfAnotherTenant_ReadingTheClient_GetsNotFound()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateClientAsync(a, "read@example.test");
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/clients/{id}")).StatusCode);

        using var b = HostOf(UserB, TenantB);
        var response = await b.GetAsync($"/clients/{id}");

        Assert.True(response.StatusCode == HttpStatusCode.NotFound || IsErrorPageRedirect(response), $"a foreign tenant got {(int)response.StatusCode} → {response.Headers.Location}");
    }

    [Fact]
    public async Task AHostOfAnotherTenant_SearchingForTheClient_FindsNothing()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateClientAsync(a, "search-me@example.test");
        var own = await a.GetStringAsync("/clients?search=search-me&page=1&pageSize=10");
        Assert.Contains(id.ToString(), own, StringComparison.OrdinalIgnoreCase);

        using var b = HostOf(UserB, TenantB);
        var found = await b.GetStringAsync("/clients?search=search-me&page=1&pageSize=10");

        Assert.DoesNotContain(id.ToString(), found, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AHostOfAnotherTenant_UpdatingOrInactivatingTheClient_IsRefused_AndTheRecordIsUnchanged()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateClientAsync(a, "keep@example.test");
        var before = await a.GetStringAsync($"/clients/{id}");

        using var b = HostOf(UserB, TenantB);
        var update = await b.PutAsJsonAsync($"/clients/{id}", new { firstName = "Hijacked", lastName = "Hijacked", email = "keep@example.test", phone = (string?)null });
        var inactivate = await b.PostAsJsonAsync($"/clients/{id}/inactivate", new { });

        Assert.False(update.IsSuccessStatusCode, $"a foreign tenant updated the client ({(int)update.StatusCode})");
        Assert.False(inactivate.IsSuccessStatusCode, $"a foreign tenant inactivated the client ({(int)inactivate.StatusCode})");
        Assert.Equal(before, await a.GetStringAsync($"/clients/{id}"));
    }

    // The app answers a bare 404 with a redirect to its error page (status-code pages), so «not found» is either.
    private static bool IsErrorPageRedirect(HttpResponseMessage response) =>
        response.StatusCode == HttpStatusCode.Redirect && response.Headers.Location?.ToString().Contains("/error/404", StringComparison.OrdinalIgnoreCase) == true;

    private static async Task<Guid> CreateClientAsync(HttpClient host, string email)
    {
        var response = await host.PostAsJsonAsync("/clients", new { firstName = "Olena", lastName = "Koval", email, phone = (string?)null, gdprConsentGiven = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private HttpClient HostOf(Guid user, Guid tenant)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.UserIdHeader, user.ToString());
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.RoleHeader, FlowOSRoles.Host);
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.TenantHeader, tenant.ToString());
        return client;
    }
}

public sealed class CrmAuthWebFactory : InMemoryStoreAuthWebFactory<CrmDbContext>;
