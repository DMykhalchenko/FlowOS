// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Account;

/// <summary>
/// #5421 — the remote half of #3842's lesson. <see cref="IsProviderRegisteredAsync"/> covers a provider
/// nobody registered; this covers one that IS registered and whose token exchange the provider then
/// REFUSES — an expired or rotated client secret above all, but equally a revoked app, a withdrawn
/// consent, or a state cookie the browser dropped. The handler's default for that is to rethrow, so the
/// exception escapes the callback as an unhandled <c>AuthenticationFailureException</c> and the person
/// sees a blank 500 at <c>/signin-google</c> — a URL they never typed, on a page with nothing to click.
/// That is what prod served from 2026-09-02 (invalid_client, measured still live 2026-09-09), and no
/// surface in the app said so.
///
/// A refused exchange is not recoverable here, so this does not retry: it names the failure in the log
/// with the provider on it, and returns the person to the door they came from — sign-in or the security
/// settings page — carrying an error code those surfaces already render. It does NOT hide the button:
/// whether a provider is offered at all is <c>AddSocialProviders</c>' question, and a secret that is
/// present but rejected is indistinguishable from a working one until the exchange is attempted.
/// </summary>
internal static class SocialAuthRemoteFailure
{
    private const string SecuritySettingsPath = "/account/settings/security";

    public static IServiceCollection AddSocialAuthRemoteFailureHandling(this IServiceCollection services)
    {
        services.PostConfigure<GoogleOptions>(
            SocialAuthSchemes.Google,
            options => options.Events.OnRemoteFailure = context => HandleAsync(context, SocialAuthSchemes.Google));

        services.PostConfigure<FacebookOptions>(
            SocialAuthSchemes.Facebook,
            options => options.Events.OnRemoteFailure = context => HandleAsync(context, SocialAuthSchemes.Facebook));

        return services;
    }

    private static Task HandleAsync(RemoteFailureContext context, string provider)
    {
        var destination = DestinationFor(provider, context.Properties?.RedirectUri);

        var logger = context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(SocialAuthRemoteFailure).FullName!);
        logger.LogWarning(
            context.Failure,
            "External sign-in with {Provider} failed at the remote step; returning the user to {Destination}",
            provider,
            destination);

        context.Response.Redirect(destination);
        context.HandleResponse();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The challenge stamped the app-side callback into <c>AuthenticationProperties.RedirectUri</c>, and it is
    /// the only thing that says which door this was: the link doors return to the security settings page, the
    /// sign-in doors to the sign-in page with the return URL they carried. A challenge that came from neither
    /// (a bookmark, a hand-built URL) has no return URL to honour and lands on sign-in.
    /// </summary>
    internal static string DestinationFor(string provider, string? appRedirectUri)
    {
        var path = appRedirectUri is null ? string.Empty : SplitPath(appRedirectUri);

        if (path.StartsWith("/account/link-", StringComparison.Ordinal))
        {
            var linkError = provider == SocialAuthSchemes.Facebook ? "facebook_link_failed" : "link_failed";
            return $"{SecuritySettingsPath}?error={linkError}";
        }

        var signInError = provider == SocialAuthSchemes.Facebook ? "facebook_failed" : "google_failed";
        return AccountEndpoints.BuildSignInUrl(ReturnUrlOf(appRedirectUri), signInError);
    }

    private static string SplitPath(string url)
    {
        var separator = url.IndexOf('?', StringComparison.Ordinal);
        return separator < 0 ? url : url[..separator];
    }

    private static string ReturnUrlOf(string? appRedirectUri)
    {
        if (string.IsNullOrWhiteSpace(appRedirectUri))
            return AccountEndpoints.SanitizeReturnUrl(null);

        var separator = appRedirectUri.IndexOf('?', StringComparison.Ordinal);
        if (separator < 0)
            return AccountEndpoints.SanitizeReturnUrl(null);

        var query = QueryHelpers.ParseQuery(appRedirectUri[separator..]);
        return AccountEndpoints.SanitizeReturnUrl(
            query.TryGetValue("returnUrl", out var values) ? values.ToString() : null);
    }
}
