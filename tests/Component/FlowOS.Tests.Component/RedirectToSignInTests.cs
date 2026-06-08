using System.Security.Claims;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class RedirectToSignInTests : FlowOSTestContext
{
    [Fact]
    public void Anonymous_User_Is_Redirected_To_SignIn_Preserving_ReturnUrl()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("admin/schedule");

        var anonymous = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, anonymous)
            .AddChildContent<RedirectToSignIn>());

        Assert.StartsWith("http://localhost/account/sign-in?returnUrl=", navigation.Uri);
        Assert.Contains("admin%2Fschedule", navigation.Uri);
    }

    [Fact]
    public void Authenticated_User_Without_Access_Is_Redirected_To_Forbidden()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "signed-in")], "test"));
        var authenticated = Task.FromResult(new AuthenticationState(user));

        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authenticated)
            .AddChildContent<RedirectToSignIn>());

        Assert.Equal("http://localhost/error/403", navigation.Uri);
    }
}
