using System.Reflection;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Account;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// SpaceOffOwner (D33-T1, DEC-296, #7540) — the owner's view of a suspended space: the name, the reason only when
// it is known, the three facts, the two keys. The reason is a closed value; no operator text can reach the page.
public sealed class TenantUnavailableSuspendedTests : FlowOSTestContext
{
    private static readonly TenantId Space = TenantId.New();

    private IRenderedComponent<TenantUnavailablePage> RenderFor(SuspendedSpaceView? view)
    {
        var client = Substitute.For<ISuspendedSpaceClient>();
        client.GetAsync(Space, Arg.Any<CancellationToken>()).Returns(view);
        Services.AddSingleton(client);
        Services.AddSingleton<AuthenticationStateProvider>(new SignedInOwner(Space));
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/tenant-unavailable");
        return Render<TenantUnavailablePage>();
    }

    [Fact]
    public void TariffUnpaid_ShowsTheSpaceName_TheReason_TheThreeFacts_AndTheTwoKeys()
    {
        var cut = RenderFor(new SuspendedSpaceView("Prostir Dykhannia", SuspensionDisplayReason.TariffUnpaid));

        Assert.Equal("Prostir Dykhannia", cut.Find(".tu-eyebrow").TextContent);
        Assert.Single(cut.FindAll(".tu-body"));
        Assert.Equal(3, cut.FindAll(".tu-fact").Count);
        Assert.Single(cut.FindAll(".tu-note"));
        Assert.Equal("/admin/settings/billing/plans", cut.Find("a.auth-submit").GetAttribute("href"));
        Assert.Equal("/admin/settings/billing/plans", cut.Find(".tu-secondary a").GetAttribute("href"));
    }

    [Fact]
    public void NotSpecified_SaysNothingOfAReason_TheFactsAndKeysRemain()
    {
        var cut = RenderFor(new SuspendedSpaceView("Prostir Dykhannia", SuspensionDisplayReason.NotSpecified));

        Assert.Empty(cut.FindAll(".tu-body"));
        Assert.Equal(3, cut.FindAll(".tu-fact").Count);
        Assert.Single(cut.FindAll("a.auth-submit"));
    }

    [Fact]
    public void ASpaceThatIsNotSuspended_ShowsNoNameAndNoReason()
    {
        var cut = RenderFor(null);

        Assert.Empty(cut.FindAll(".tu-eyebrow"));
        Assert.Empty(cut.FindAll(".tu-body"));
    }

    [Fact]
    public void WhatTheOwnerIsGiven_CarriesNoFreeText_ExceptTheSpacesOwnName()
    {
        var strings = typeof(SuspendedSpaceView).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name);

        Assert.Equal([nameof(SuspendedSpaceView.Name)], strings);
    }

}

// A signed-in user of a space, for a page that reads the tenant from the user's claim; no tenant gives a user without one.
internal sealed class SignedInOwner(TenantId? tenant = null) : AuthenticationStateProvider
{
    public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            tenant is { } id ? [new Claim("tenant_id", id.Value.ToString())] : [], "test"))));
}
