// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

/// <summary>
/// #5421 — prod's Google client secret was rejected (invalid_client) and the refusal reached the browser as
/// an unhandled exception. These pin the two halves of the fix: that a handler is attached at all, and where
/// it sends the person.
/// </summary>
public sealed class SocialAuthRemoteFailureTests
{
    [Fact]
    public void Google_Sign_In_Failure_Returns_To_Sign_In_With_The_Return_Url_It_Carried()
        => Assert.Equal(
            "/account/sign-in?error=google_failed&returnUrl=%2Fadmin%2Fcrm",
            SocialAuthRemoteFailure.DestinationFor(
                SocialAuthSchemes.Google, "/account/google-callback?returnUrl=%2Fadmin%2Fcrm"));

    [Fact]
    public void Facebook_Sign_In_Failure_Carries_Its_Own_Error_Code()
        => Assert.Equal(
            "/account/sign-in?error=facebook_failed&returnUrl=%2Fme%2Ffeed",
            SocialAuthRemoteFailure.DestinationFor(
                SocialAuthSchemes.Facebook, "/account/facebook-callback?returnUrl=%2Fme%2Ffeed"));

    [Fact]
    public void Google_Link_Failure_Returns_To_Security_Settings_Not_To_Sign_In()
        => Assert.Equal(
            "/account/settings/security?error=link_failed",
            SocialAuthRemoteFailure.DestinationFor(
                SocialAuthSchemes.Google, "/account/link-google-callback"));

    [Fact]
    public void Facebook_Link_Failure_Returns_To_Security_Settings()
        => Assert.Equal(
            "/account/settings/security?error=facebook_link_failed",
            SocialAuthRemoteFailure.DestinationFor(
                SocialAuthSchemes.Facebook, "/account/link-facebook-callback?returnUrl=%2Fme%2Ffeed"));

    [Theory]
    [InlineData(null)]
    [InlineData("/account/google-callback")]
    [InlineData("/account/google-callback?returnUrl=https%3A%2F%2Fevil.example%2Fsteal")]
    public void A_Challenge_With_No_Honourable_Return_Url_Lands_On_Sign_In_At_Home(string? appRedirectUri)
        => Assert.Equal(
            "/account/sign-in?error=google_failed&returnUrl=%2Fme%2Fworkspace",
            SocialAuthRemoteFailure.DestinationFor(SocialAuthSchemes.Google, appRedirectUri));

    /// <summary>
    /// Asserting that <c>OnRemoteFailure</c> is merely non-null would pass with the wiring deleted:
    /// <c>RemoteAuthenticationEvents</c> ships a no-op default. So this invokes the handler and reads
    /// the response it wrote.
    /// </summary>
    [Fact]
    public async Task The_Attached_Handler_Redirects_Instead_Of_Letting_The_Failure_Escape()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSocialAuthRemoteFailureHandling();
        var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<GoogleOptions>>().Get(SocialAuthSchemes.Google);
        var httpContext = new DefaultHttpContext { RequestServices = provider };
        var scheme = new AuthenticationScheme(
            SocialAuthSchemes.Google, SocialAuthSchemes.Google, typeof(GoogleHandler));
        var context = new RemoteFailureContext(
            httpContext, scheme, options, new Exception("OAuth token endpoint failure: invalid_client"))
        {
            Properties = new AuthenticationProperties { RedirectUri = "/account/google-callback?returnUrl=%2Fadmin%2Fcrm" },
        };

        await options.Events.OnRemoteFailure(context);

        Assert.True(context.Result.Handled);
        Assert.Equal(StatusCodes.Status302Found, httpContext.Response.StatusCode);
        Assert.Equal(
            "/account/sign-in?error=google_failed&returnUrl=%2Fadmin%2Fcrm",
            httpContext.Response.Headers.Location.ToString());

        var facebookOptions = provider.GetRequiredService<IOptionsMonitor<FacebookOptions>>()
            .Get(SocialAuthSchemes.Facebook);
        var facebookHttpContext = new DefaultHttpContext { RequestServices = provider };
        var facebookContext = new RemoteFailureContext(
            facebookHttpContext,
            new AuthenticationScheme(SocialAuthSchemes.Facebook, SocialAuthSchemes.Facebook, typeof(FacebookHandler)),
            facebookOptions,
            new Exception("access_denied"))
        {
            Properties = new AuthenticationProperties { RedirectUri = "/account/link-facebook-callback" },
        };

        await facebookOptions.Events.OnRemoteFailure(facebookContext);

        Assert.True(facebookContext.Result.Handled);
        Assert.Equal(
            "/account/settings/security?error=facebook_link_failed",
            facebookHttpContext.Response.Headers.Location.ToString());
    }
}
