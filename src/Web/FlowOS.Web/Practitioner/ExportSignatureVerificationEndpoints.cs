// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Signing;

namespace FlowOS.Web.Practitioner;

// #4361 (DEC-089) — public verification path for a TrustHistoryExport's (#4360) detached platform
// signature. Deliberately anonymous and decoupled from the export's own shape: the caller (a new
// platform, a researcher, the actor themself) supplies the exact canonical bytes it holds, base64,
// plus the keyId and signature the export carried. This endpoint answers only "does this signature
// verify against the platform's key for that keyId" — it does not fetch, store, or know about exports.
internal static class ExportSignatureVerificationEndpoints
{
    internal static IEndpointRouteBuilder MapExportSignatureVerificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/trust/export/verify", (
            VerifyExportSignatureRequest request,
            IExportSigner signer) =>
        {
            byte[] payload;
            try
            {
                payload = Convert.FromBase64String(request.PayloadBase64);
            }
            catch (FormatException)
            {
                return Results.BadRequest(new { error = "trust.export_verify.payload_not_base64" });
            }

            var signature = new PlatformSignature(request.KeyId, request.SignatureBase64);
            var valid = signer.Verify(payload, signature);
            return Results.Ok(new VerifyExportSignatureResponse(valid));
        })
        .AllowAnonymous();

        return app;
    }
}

internal sealed record VerifyExportSignatureRequest(string PayloadBase64, string KeyId, string SignatureBase64);

internal sealed record VerifyExportSignatureResponse(bool Valid);
