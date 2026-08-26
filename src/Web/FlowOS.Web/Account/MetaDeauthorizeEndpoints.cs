// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// #4521 — Meta's deauthorize callback, the counterpart #3855 did not build. Meta posts here when a
/// person removes FlowOS from their Facebook account; before this endpoint existed that event reached
/// us in no form at all, and the security settings page went on offering a Facebook sign-in as though
/// nothing had happened.
///
/// It is ANONYMOUS for the same reason the deletion callback is: Meta calls it server-to-server, and
/// the person it concerns may hold no FlowOS credential to authenticate with. The signature IS the
/// authentication (see <see cref="MetaSignedRequest"/>).
///
/// **Deauthorising is not a deletion request, and this endpoint deletes nothing.** Removing an app's
/// access says "stop using my Facebook data", not "erase my account" — the deletion path already
/// exists separately for that (<see cref="MetaDataDeletionEndpoints"/>), and conflating the two would
/// destroy an account over a permission change.
/// </summary>
public static class MetaDeauthorizeEndpoints
{
    public static WebApplication MapMetaDeauthorizeEndpoints(this WebApplication app)
    {
        app.MapPost("/account/facebook-deauthorize", HandleFacebookDeauthorize)
           .AllowAnonymous()
           // Meta posts server-to-server with no antiforgery token, like every other external callback here.
           .DisableAntiforgery();

        return app;
    }

    private static async Task<IResult> HandleFacebookDeauthorize(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(typeof(MetaDeauthorizeEndpoints));

        var payload = await MetaCallbackRequest
            .TryReadVerifiedPayloadAsync(ctx, configuration, logger, "deauthorize", cancellationToken)
            .ConfigureAwait(false);

        if (payload is null)
            return MetaCallbackRequest.Refused();

        var user = await userManager.FindByLoginAsync(SocialAuthSchemes.Facebook, payload.UserId).ConfigureAwait(false);

        // Nobody here by that provider key is a normal outcome, not a fault: the person may have unlinked
        // in FlowOS first, or never have linked this provider here at all. Meta is told OK either way — a
        // 500 would have it retry forever over an account that does not exist, and an answer that differed
        // by whether the account existed would make this an account-existence oracle keyed by Facebook id.
        if (user is null)
        {
            logger.LogInformation("Meta deauthorize callback: no local account for the given provider key.");
            return Results.Ok();
        }

        var logins = await userManager.GetLoginsAsync(user);

        // By ProviderKey, not merely by provider name. One account can hold TWO Facebook logins with
        // different app-scoped user ids — HandleFacebookCallback adds one unconditionally whenever the
        // e-mail matches an existing user, which is exactly what happens after Meta reissues app-scoped
        // ids (#4520's app recreation). Matching on the name alone would remove whichever row the store
        // returned first: possibly the OTHER one, leaving the deauthorised link in place and breaking a
        // link the person never touched.
        var facebookLogin = logins.FirstOrDefault(
            l => l.LoginProvider == SocialAuthSchemes.Facebook
                 && string.Equals(l.ProviderKey, payload.UserId, StringComparison.Ordinal));

        if (facebookLogin is null)
        {
            logger.LogInformation("Meta deauthorize callback: the account holds no Facebook login to remove.");
            return Results.Ok();
        }

        // The same last-credential guard HandleUnlinkFacebook applies to the in-app button, and for a
        // sharper reason here: the person did not ask FlowOS for anything, so a silent unlink that leaves
        // them with no way in is a lockout they never requested and cannot see. Deauthorising does NOT
        // break Facebook sign-in — Meta re-runs the permission dialog and re-issues the same app-scoped
        // user id, so the link they keep still works. Removing their only credential is the harm here;
        // keeping it is not.
        // "Another way in" is a password or a login from a DIFFERENT provider. A second FACEBOOK row is
        // deliberately not counted: after an app-scoped-id reissue the other one is the stale, dead key,
        // and counting it would license the very lockout this guard exists to prevent.
        var hasPassword = await userManager.HasPasswordAsync(user);
        var hasAnotherProvider = logins.Any(l => l.LoginProvider != SocialAuthSchemes.Facebook);
        if (!hasPassword && !hasAnotherProvider)
        {
            logger.LogWarning(
                "Meta deauthorize callback: Facebook is the only credential on this account, so the login "
                + "was KEPT — removing it would lock the person out of an account they can still recover "
                + "by signing in with Facebook again.");
            return Results.Ok();
        }

        // RemoveLoginAsync REPORTS failure rather than throwing (a concurrency-stamp mismatch, a transient
        // store error). Answering Meta 200 on a failed removal would claim the endpoint's only job was done
        // while the link survives, and Meta never retries a 200 — so the log must not say "unlinked" unless
        // it was.
        // Remembered BEFORE the row goes, and persisted first: if the update failed after the removal we
        // would have destroyed the deletion callback's only key and recorded nothing in its place.
        user.RecordFacebookDeauthorization(facebookLogin.ProviderKey);
        var remembered = await userManager.UpdateAsync(user);
        if (!remembered.Succeeded)
        {
            logger.LogError(
                "Meta deauthorize callback: could not record the deauthorised Facebook id ({Errors}); the "
                + "login was left in place rather than unlinked, so a later deletion request can still "
                + "resolve this account. Asking Meta to retry.",
                string.Join("|", remembered.Errors.Select(e => e.Description)));
            return Results.StatusCode(StatusCodes.Status500InternalServerError);
        }

        var removed = await userManager.RemoveLoginAsync(user, facebookLogin.LoginProvider, facebookLogin.ProviderKey);
        if (!removed.Succeeded)
        {
            logger.LogError(
                "Meta deauthorize callback: unlinking the Facebook login FAILED ({Errors}); asking Meta to retry.",
                string.Join("|", removed.Errors.Select(e => e.Description)));
            return Results.StatusCode(StatusCodes.Status500InternalServerError);
        }

        logger.LogInformation(
            "Meta deauthorize callback: Facebook login unlinked; the account keeps its other credentials.");

        return Results.Ok();
    }
}
