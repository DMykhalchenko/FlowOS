// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Pentest A (#9891, OWASP A01) — a Host of studio B is refused the memberships of studio A. The tenant is read from the
/// principal's claim, never from the request, so the route and body ids of studio A's data are only reachable through studio A.
/// </summary>
public sealed class MembershipCrossTenantEndpointTests(MembershipsAuthWebFactory factory)
    : IClassFixture<MembershipsAuthWebFactory>
{
    private static readonly Guid UserA = Guid.Parse("98910000-0000-4000-8000-0000000000a1");
    private static readonly Guid UserB = Guid.Parse("98910000-0000-4000-8000-0000000000b1");
    private static readonly Guid TenantA = Guid.Parse("98910000-0000-4000-8000-0000000000aa");
    private static readonly Guid TenantB = Guid.Parse("98910000-0000-4000-8000-0000000000bb");
    private static readonly Guid ClientOfA = Guid.Parse("98910000-0000-4000-8000-0000000000ca");

    private readonly MembershipsAuthWebFactory _factory = factory.ResetPlatformStore()
        .ResetStore<MembershipsAuthWebFactory, MembershipsDbContext>();

    [Fact]
    public async Task TheOwnerOfTheMembership_SeesIt()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateMembershipAsync(a);

        var list = await ListAsync(a, ClientOfA);

        Assert.Contains(id.ToString(), list, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AHostOfAnotherTenant_ListingAClientOfTheFirst_GetsNothing()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateMembershipAsync(a);
        Assert.Contains(id.ToString(), await ListAsync(a, ClientOfA), StringComparison.OrdinalIgnoreCase);

        using var b = HostOf(UserB, TenantB);
        var list = await ListAsync(b, ClientOfA);

        Assert.DoesNotContain(id.ToString(), list, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AHostOfAnotherTenant_SuspendingTheMembership_IsRefused_AndItStaysActive()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateMembershipAsync(a);
        var before = await ListAsync(a, ClientOfA);

        using var b = HostOf(UserB, TenantB);
        var response = await b.PostAsJsonAsync($"/memberships/{id}/suspend", new { reasonCode = "x" });

        Assert.False(response.IsSuccessStatusCode, $"a foreign tenant suspended the membership ({(int)response.StatusCode})");
        Assert.Equal(before, await ListAsync(a, ClientOfA));
    }

    private static async Task<Guid> CreateMembershipAsync(HttpClient host)
    {
        var response = await host.PostAsJsonAsync("/memberships", new
        {
            clientId = ClientOfA,
            planName = "10 classes",
            visits = 10,
            validFrom = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
            validUntil = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<string> ListAsync(HttpClient host, Guid clientId)
    {
        var response = await host.GetAsync($"/memberships?clientId={clientId}&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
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
