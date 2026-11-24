using Bunit;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using FlowOS.Web.Components.Pages.Errors;
using FlowOS.Web.Errors;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D32-E2 (DEC-292, #7529) — the 403 names the account the person is signed in as, so a wrong account is
// recognisable; an anonymous visitor gets the one door instead.
public sealed class ForbiddenPageTests : FlowOSTestContext
{
    private sealed class FakeIdentity(SignedInIdentity? identity) : IErrorPageIdentityClient
    {
        public Task<SignedInIdentity?> GetAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(identity);
    }

    private sealed class FixedAuthStateProvider(ClaimsPrincipal principal) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(principal));
    }

    private void SignInAs(params Claim[] claims) =>
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(
            new ClaimsPrincipal(claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "test"))));

    [Fact]
    public void SignedIn_NamesTheAccount_AndOffersFeedAndAnotherAccount()
    {
        SignInAs(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()));
        Services.AddSingleton<IErrorPageIdentityClient>(new FakeIdentity(new SignedInIdentity("Olena Koval", "•••• 1245")));

        var cut = Render<ForbiddenPage>();

        Assert.Contains("Olena Koval", cut.Find(".fb-who-name").TextContent);
        Assert.Contains("•••• 1245", cut.Find(".fb-who-name").TextContent);
        Assert.Equal("O", cut.Find(".fb-avatar").TextContent);
        Assert.Equal("/me/feed", cut.Find("a.fb-primary").GetAttribute("href"));
        Assert.Equal("/account/logout", cut.Find("form.fb-signout").GetAttribute("action"));
        Assert.Equal("post", cut.Find("form.fb-signout").GetAttribute("method"));
        Assert.Equal("submit", cut.Find("form.fb-signout button.fb-secondary").GetAttribute("type"));
    }

    [Fact]
    public void Anonymous_OffersOnlySignIn_AndNamesNoOne()
    {
        SignInAs();
        Services.AddSingleton<IErrorPageIdentityClient>(new FakeIdentity(null));

        var cut = Render<ForbiddenPage>();

        Assert.Empty(cut.FindAll(".fb-who"));
        Assert.Equal("/account/sign-in", cut.Find("a.fb-primary").GetAttribute("href"));
        Assert.Empty(cut.FindAll("a.fb-secondary"));
    }
}
