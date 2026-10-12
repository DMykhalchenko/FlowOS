// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// #3855 — Meta's data-deletion callback. Meta requires an app using Facebook Login to offer a route by
/// which a person who deletes the app (or their Facebook account) has their data here deleted too; without
/// one the app cannot be published, and the GDPR obligation stands regardless of publishing.
///
/// It is ANONYMOUS by necessity: Meta calls it server-to-server, and the person it concerns may hold no
/// FlowOS credential at all — having only ever signed in through Facebook, they cannot log in to ask.
/// The signature IS the authentication (see <see cref="MetaSignedRequest"/>).
/// </summary>
public static class MetaDataDeletionEndpoints
{
    internal const string StatusRoute = "/data-deletion";

    public static WebApplication MapMetaDataDeletionEndpoints(this WebApplication app)
    {
        app.MapPost("/account/facebook-data-deletion", HandleFacebookDataDeletion)
           .AllowAnonymous()
           // Meta posts server-to-server with no antiforgery token, like every other external callback here.
           .DisableAntiforgery();

        return app;
    }

    private static async Task<IResult> HandleFacebookDataDeletion(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        EnsureAccountDeletionRequestedHandler ensureDeletion,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(typeof(MetaDataDeletionEndpoints));

        var payload = await MetaCallbackRequest
            .TryReadVerifiedPayloadAsync(ctx, configuration, logger, "data-deletion", cancellationToken)
            .ConfigureAwait(false);

        if (payload is null)
            return MetaCallbackRequest.Refused();

        var user = await userManager.FindByLoginAsync(SocialAuthSchemes.Facebook, payload.UserId).ConfigureAwait(false);

        // #4521 — the login row may already be gone: Meta fires the deauthorize callback for the same app
        // removal, in no guaranteed order, and that one unlinks. Without this fallback an erasure request
        // arriving second would find nobody and open nothing, while still answering "accepted".
        if (user is null)
        {
            user = userManager.Users
                .FirstOrDefault(u => u.DeauthorizedFacebookUserId == payload.UserId);

            if (user is not null)
            {
                // The retention existed to make this moment possible; it has no further purpose.
                user.ClearFacebookDeauthorization();
                await userManager.UpdateAsync(user).ConfigureAwait(false);
            }
        }

        // A signed request naming nobody we know is NOT an error: the person may have already been
        // deleted, or never linked this provider here at all. Meta gets a real confirmation either way —
        // a 500 would have it retry forever over an account that does not exist (#3842's shape: the
        // absence of a thing must be an honest answer, not a crash).
        if (user is null)
        {
            logger.LogInformation("Meta data-deletion callback: no local account for the given provider key.");

            // The code handed back here resolves to nothing on the status page — deliberately, and the page
            // says so in plain words rather than pretending a request exists. Uniformity is also the safer
            // shape: an answer that differed by whether the account existed would make this endpoint an
            // account-existence oracle keyed by Facebook user id.
            return DeletionAccepted(ctx, PrivacyRequestId.New());
        }

        var requestId = await ensureDeletion
            .HandleAsync(new EnsureAccountDeletionRequestedCommand(PlatformActorId.From(user.Id)), cancellationToken)
            .ConfigureAwait(false);

        logger.LogInformation(
            "Meta data-deletion callback accepted; privacy request {RequestId} is open.", requestId.Value);

        return DeletionAccepted(ctx, requestId);
    }

    // Meta reads exactly these two keys and shows the url to the person as "check the status of your
    // request", so the code must be resolvable there without a login.
    private static IResult DeletionAccepted(HttpContext ctx, PrivacyRequestId requestId)
    {
        var code = requestId.Value.ToString("N");
        var origin = FlowOS.Web.Presentation.PublicOrigin.Resolve(
            ctx.RequestServices.GetRequiredService<IConfiguration>(), ctx.Request);
        return Results.Ok(new
        {
            url = $"{origin}{StatusRoute}?code={code}",
            confirmation_code = code,
        });
    }
}
