// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Pentest A (#9891, OWASP A01) — the REST groups of the studio's own data (/clients, /payments, /schedule's writes and the
/// Telegram admin door) are for the studio's staff, not for whoever happens to carry a tenant_id claim. /clients and /payments
/// were registered with a bare RequireAuthorization(): the same gap #8678 closed for /memberships, found by the same audit.
/// </summary>
/// <remarks>
/// Authorization runs before the endpoint, so a refusal needs no working database — the same recipe as
/// <see cref="MembershipEndpointsAuthorizationTests"/>. The control is the Host row: it must get PAST the gate (any answer
/// except a refusal, including the fake database throwing), so an assertion that always passed would not pass for both.
/// </remarks>
public sealed class StudioStaffEndpointsAuthorizationTests(MembershipsAuthWebFactory factory)
    : IClassFixture<MembershipsAuthWebFactory>
{
    private static readonly Guid UserId = Guid.Parse("98910000-0000-4000-8000-000000000001");
    private static readonly Guid TenantId = Guid.Parse("98910000-0000-4000-8000-0000000000aa");
    private static readonly Guid SomeId = Guid.Parse("98910000-0000-4000-8000-0000000000bb");

    private readonly MembershipsAuthWebFactory _factory = factory.ResetPlatformStore();

    public static TheoryData<string, string> StaffRoutes => new()
    {
        { "GET", "/clients" },
        { "GET", $"/clients/{SomeId}" },
        { "POST", "/clients" },
        { "PUT", $"/clients/{SomeId}" },
        { "POST", $"/clients/{SomeId}/inactivate" },
        { "POST", $"/clients/{SomeId}/reactivate" },
        { "GET", "/payments" },
        { "POST", "/schedule" },
        { "POST", $"/schedule/{SomeId}/open" },
        { "DELETE", $"/schedule/{SomeId}" },
        { "GET", "/api/admin/telegram/status" },
        { "POST", "/api/admin/telegram/connect" },
    };

    // #12391 — the two staff checkout doors signed with whatever payee an existing order carried and sent the provider's callback to a URL from
    // the request body. Nothing in the product called them: the payment link builds its own checkout and its own URLs on the server.
    [Fact]
    public void NoHttpDoorOpensACheckoutFromTheRequestBody()
    {
        var posts = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("POST") is true)
            .Select(e => "/" + e.RoutePattern.RawText!.Trim('/'))
            .ToList();

        Assert.Contains("/payments/mono/callback", posts);
        Assert.DoesNotContain("/payments/checkout", posts);
        Assert.DoesNotContain("/payments/mono/checkout", posts);
    }

    [Theory]
    [MemberData(nameof(StaffRoutes))]
    public async Task ATenantBoundTeacher_IsRefused(string method, string route)
    {
        using var client = Client(FlowOSRoles.Teacher);

        AssertRefused(await Send(client, method, route), method, route);
    }

    [Theory]
    [MemberData(nameof(StaffRoutes))]
    public async Task ATelegramMiniAppPrincipalWithNoRole_IsRefused(string method, string route)
    {
        using var client = Client(role: null, telegram: true);

        AssertRefused(await Send(client, method, route), method, route);
    }

    [Theory]
    [MemberData(nameof(StaffRoutes))]
    public async Task AHost_GetsPastTheGate(string method, string route)
    {
        using var client = Client(FlowOSRoles.Host);

        HttpResponseMessage response;
        try
        {
            response = await Send(client, method, route);
        }
        catch (Exception)
        {
            return;
        }

        Assert.False(IsRefusal(response), $"{method} {route} refused a Host of the tenant ({(int)response.StatusCode} → {response.Headers.Location})");
    }

    // A refusal is 401/403 or the redirect to sign-in or /error/403. Any OTHER redirect (the error page a failing handler is answered
    // with) is the endpoint having run, which is what the Host control needs to tell apart.
    private static bool IsRefusal(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized
        || (response.StatusCode == HttpStatusCode.Redirect
            && response.Headers.Location?.ToString() is { } where
            && (where.Contains("sign-in", StringComparison.OrdinalIgnoreCase) || where.Contains("/error/403", StringComparison.OrdinalIgnoreCase)));

    private static void AssertRefused(HttpResponseMessage response, string method, string route) =>
        Assert.True(IsRefusal(response), $"{method} {route} must refuse a principal without the StudioStaff role before the endpoint runs; got {(int)response.StatusCode}");

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, string route)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), route);
        if (method is "POST" or "PUT")
        {
            request.Content = JsonContent.Create(new { });
        }

        return client.SendAsync(request);
    }

    private HttpClient Client(string? role, bool telegram = false)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.UserIdHeader, UserId.ToString());
        if (role is not null)
        {
            client.DefaultRequestHeaders.Add(MembershipsAuthHandler.RoleHeader, role);
        }

        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.TenantHeader, TenantId.ToString());
        if (telegram)
        {
            client.DefaultRequestHeaders.Add(MembershipsAuthHandler.TelegramHeader, "1");
        }

        return client;
    }
}
