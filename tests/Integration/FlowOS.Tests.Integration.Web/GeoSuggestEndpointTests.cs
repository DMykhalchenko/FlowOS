using System.Net;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #4081 — <c>/geo/suggest</c> had no test asserting WHO may call it, and that is exactly where it broke.
///
/// <para>
/// The endpoint was authenticated <i>and</i> tenant-scoped (#3537), on the stated reasoning that its only
/// caller was a studio owner in settings. #3886 added a practitioner's own profile and #4081 a student's;
/// a student holds no tenant claim, so the gate answered <c>Forbid</c>, cookie auth turned that into a
/// redirect, and <c>geo-suggest.js</c> parsed the sign-in PAGE as a suggestion list. The menu was
/// permanently empty — and an empty menu is byte-identical to "your query matched nothing", so nothing
/// about it looked broken. 1900+ green component tests said nothing either: every one of them stubs the
/// JS module, so no test in the repository had ever asked this endpoint a question.
/// </para>
/// <para>
/// Hence both halves here, in one file. Widening an authorization gate is only safe next to the assertion
/// that it still refuses someone — "a student is served" alone passes just as well for a gate deleted
/// outright, which is a different and much worse change.
/// </para>
/// <para>
/// The queries are deliberately under <c>PhotonGeoSuggestionProvider</c>'s 3-character floor, so every
/// case returns <c>[]</c> without an outbound geocoder call: what is under test is the AUTHORIZATION
/// decision, and a test that reaches the public internet to assert it would be flaky about something it
/// never meant to measure.
/// </para>
/// </summary>
public sealed class GeoSuggestEndpointTests(IntegrationsAdminWebFactory factory) : IClassFixture<IntegrationsAdminWebFactory>
{
    private static readonly Guid UserId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid Tenant = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private readonly IntegrationsAdminWebFactory _factory = factory;


    // The regression itself: a signed-in student carries no tenant claim, and must still be served.
    [Fact]
    public async Task AnAuthenticatedCallerWithNoTenantClaim_IsServed()
    {
        using var client = Client();
        AuthenticateAs(client, FlowOSRoles.Student, withTenant: false);

        var response = await client.GetAsync("/geo/suggest?q=ab");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The control. Without it, the test above cannot tell a correctly-widened gate from no gate at all —
    // and an open geocoding proxy is the abuse surface #3537 was written to prevent.
    [Fact]
    public async Task AnAnonymousCaller_IsStillRefused()
    {
        using var client = Client();

        var response = await client.GetAsync("/geo/suggest?q=ab");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.Redirect,
            $"an anonymous caller must not reach the geocoder proxy; got {(int)response.StatusCode}");
    }

    // The call site that already worked keeps working — this change widens the gate, it does not move it.
    [Fact]
    public async Task ATenantHoldingCaller_IsStillServed()
    {
        using var client = Client();
        AuthenticateAs(client, FlowOSRoles.Host, withTenant: true);

        var response = await client.GetAsync("/geo/suggest?q=ab");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static void AuthenticateAs(HttpClient client, string role, bool withTenant)
    {
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.UserIdHeader, UserId.ToString());
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.RoleHeader, role);
        if (withTenant)
            client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.TenantHeader, Tenant.ToString());
    }
}
