using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Profile;
using FlowOS.Web.Practitioner;
using System.Reflection;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-P10 (owner 09.11): /practitioner/profile is not a page any more. The owner sees their profile as their public page `/p/{slug}`; a host with no practitioner profile
// goes to the page of their space; a person with neither goes to «Профіль і вхід». The route stays so old links and the menu's key land somewhere.
public sealed class PractitionerProfileRedirectTests : FlowOSTestContext
{
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly IStudioSettingsClient _studio = Substitute.For<IStudioSettingsClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());

    public PractitionerProfileRedirectTests()
    {
        Services.AddSingleton(_practitioners);
        Services.AddSingleton(_studio);
    }

    [Fact]
    public void AnOwnerWithAProfile_GoesToTheirPublicPage()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PractitionerProfileDto?>(ProfileWithSlug("daria-koval")));

        RenderFor(tenant: null);

        Assert.EndsWith("/p/daria-koval", Nav.Uri);
    }

    [Fact]
    public void AHostWithNoPractitionerProfile_GoesToThePageOfTheirSpace()
    {
        var tenant = TenantId.New();
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PractitionerProfileDto?>(null));
        _studio.GetSlugAsync(tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<string?>("prostir"));

        RenderFor(tenant);

        Assert.EndsWith("/s/prostir", Nav.Uri);
    }

    [Fact]
    public void APersonWithNeither_GoesToProfileAndSignIn()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PractitionerProfileDto?>(null));

        RenderFor(tenant: null);

        Assert.EndsWith("/settings?active=profile", Nav.Uri);
    }

    // #2647 — FacetRoutes.Profile maps BOTH Teacher and Host to /practitioner/profile, so the route must admit whichever policy lets a Host in, not the narrow Teacher-only one
    // (a Host-only account used to be routed here by the dock itself straight into a 403). Two [Authorize] attributes stack (the page's own and the folder's bare one), so assert over all.
    [Fact]
    public void AuthorizePolicy_AcceptsHostAsWellAsTeacher()
    {
        var attributes = typeof(PractitionerProfilePage).GetCustomAttributes<AuthorizeAttribute>().ToList();
        Assert.Contains(attributes, a => a.Policy == AuthorizationPolicies.PractitionerOrHost);
        Assert.DoesNotContain(attributes, a => a.Policy == AuthorizationPolicies.Practitioner);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private static PractitionerProfileDto ProfileWithSlug(string slug) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", slug, "Active", [], [], null, null, new DateTimeOffset(2031, 3, 12, 0, 0, 0, TimeSpan.Zero));

    private void RenderFor(TenantId? tenant)
    {
        var claims = new List<Claim> { new(FlowClaimTypes.PlatformActorId, _actor.Value.ToString()) };
        if (tenant is { } t)
            claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, t.Value.ToString()));

        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerProfilePage>());
    }
}
