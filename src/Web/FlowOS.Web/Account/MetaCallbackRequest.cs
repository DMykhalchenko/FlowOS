// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Account;

/// <summary>
/// #4521 — the body-reading half of a Meta server-to-server callback, shared by every such endpoint.
///
/// Extracted from <see cref="MetaDataDeletionEndpoints"/> rather than copied into the deauthorize
/// callback beside it: the guards below are not obvious, they were each written against an observed
/// prod failure (#4318), and a second hand-written copy would carry the same bugs back one endpoint
/// over. <see cref="MetaSignedRequest"/> remains the signature check; this is only how the signed
/// request is got out of the request safely.
/// </summary>
internal static class MetaCallbackRequest
{
    /// <summary>
    /// The one body every rejection returns. Naming WHICH check failed would make these endpoints an
    /// oracle for probing the app secret.
    /// </summary>
    internal static IResult Refused() => Results.BadRequest(new { error = "invalid_signed_request" });

    /// <summary>
    /// Returns the verified payload, or null when the request must be refused — having already logged
    /// the reason. The caller answers <see cref="Refused"/> and never distinguishes the cases to Meta.
    /// </summary>
    internal static async Task<MetaSignedRequest.Payload?> TryReadVerifiedPayloadAsync(
        HttpContext ctx,
        IConfiguration configuration,
        ILogger logger,
        string callback,
        CancellationToken cancellationToken)
    {
        // #4318 — the endpoint is anonymous and internet-facing, so a request that is not form-encoded is
        // ordinary traffic, not an incident. ReadFormAsync THROWS on a foreign Content-Type, which answered
        // 500 and wrote an Error line into the prod journal (2026-08-22T05:43Z), and every such line pages
        // the incidents topic via FlowOSProdAppErrors.
        if (!ctx.Request.HasFormContentType)
        {
            logger.LogWarning("Meta {Callback} callback rejected: request body was not form-encoded.", callback);
            return null;
        }

        // HasFormContentType above is necessary but NOT sufficient: it accepts any multipart/form-data
        // media type without checking that a boundary is present, and ReadFormAsync then throws
        // InvalidDataException — as it also does when a urlencoded body exceeds the FormOptions limits.
        // Nothing catches that (DomainProblemDetailsMiddleware only handles dot-namespaced
        // InvalidOperationException), so a header of `multipart/form-data` with no boundary would have
        // answered 500 exactly like the Content-Type case this guard was added for.
        IFormCollection form;
        try
        {
            form = await ctx.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            logger.LogWarning("Meta {Callback} callback rejected: form body could not be read.", callback);
            return null;
        }

        var payload = MetaSignedRequest.Verify(
            form["signed_request"].ToString(),
            configuration["Auth:Social:Facebook:AppSecret"]);

        if (payload is null)
            logger.LogWarning("Meta {Callback} callback rejected: signed_request did not verify.", callback);

        return payload;
    }
}
