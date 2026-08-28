// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — <c>GET /privacy/export/{packageId}?token=…</c>, the one way the assembled dossier is handed
/// over.
/// </summary>
/// <remarks>
/// <para><b>Anonymous, and that is the design rather than a gap.</b> Possession of the token IS the claim
/// (<c>DataExportDeliveryLink</c>): the person may open the link from a mail client on a device they have
/// never signed in on, and a sign-in wall would refuse exactly the case the link exists for. The
/// confidentiality model is the three-part one ADR-0011 states and the owner ruling on #4539 restated — a
/// private bucket, a non-enumerable key, and an expiring, use-budgeted token.</para>
///
/// <para><b>Every refusal is one flat 404.</b> The aggregate distinguishes a wrong token from an expired
/// one from an exhausted one, deliberately, so the operator handling a fallback can tell a stale link from
/// a wrong one — and just as deliberately, that distinction is for the log and never for the response.
/// Rendering them apart would tell a guesser which half of their guess was right, and would tell anyone
/// holding a stale link that a package exists at all.</para>
///
/// <para><b>The use is spent before the bytes are read, not after.</b> That order costs a budgeted use on
/// a store read that then fails — the honest trade: the alternative serves the archive and only afterwards
/// records that it was served, so a crash between the two hands out an unbudgeted, uncounted copy of a
/// complete personal dossier.</para>
/// </remarks>
internal static class DataExportDownloadEndpoints
{
    private const string Prefix = "/privacy/export";

    // The name the person's browser saves it as. Not the storage reference: that is the opaque key the
    // bucket addresses bytes by, and putting it in a filename would publish it to every mail client,
    // download folder and screenshot the archive passes through.
    private const string FileName = "flowos-data-export.zip";

    /// <summary>The app-relative link a delivery notification carries.</summary>
    internal static string RouteFor(DataExportPackageId packageId, string token) =>
        $"{Prefix}/{packageId.Value}?token={Uri.EscapeDataString(token)}";

    /// <summary>
    /// The same link WITHOUT the credential — what is recorded on the privacy request as its artefact.
    /// </summary>
    /// <remarks>
    /// The artefact reference is displayed in the platform privacy queue, so it must not be the tokenised
    /// link: that would hand every operator who opens the queue a working key to the person's complete
    /// dossier, defeating the point of a token addressed to one recipient. Without the token this is a
    /// stable, meaningful pointer to WHERE the export was handed over, and it answers 404 to anyone who
    /// follows it — which is the correct behaviour for both readers.
    /// </remarks>
    internal static string ArtifactReferenceFor(DataExportPackageId packageId) => $"{Prefix}/{packageId.Value}";

    internal static IEndpointRouteBuilder MapDataExportDownloadEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet($"{Prefix}/{{packageId:guid}}", async (
            Guid packageId,
            [FromQuery] string? token,
            ConsumeDataExportLinkHandler consume,
            IPrivacyExportStore store,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger(typeof(DataExportDownloadEndpoints).FullName!);

            if (string.IsNullOrWhiteSpace(token))
                return Results.NotFound();

            string reference;

            try
            {
                // The aggregate decides — a wrong token, an expired link, an exhausted one, a package with
                // no link at all. This endpoint re-checks none of them: ADR-0011 §3, an access rule
                // enforced at the edge holds exactly until a second caller appears.
                reference = await consume.HandleAsync(new ConsumeDataExportLinkCommand(new DataExportPackageId(packageId), token), ct);
            }
            catch (InvalidOperationException ex)
            {
                // Every domain refusal, one answer. The code reaches the log, where the distinction is for.
                logger.LogInformation(
                    "Data-export download refused for package {PackageId}: {Code}.", packageId, ex.Message);
                return Results.NotFound();
            }

            var bytes = await store.GetAsync(reference, ct);

            if (bytes is null)
            {
                // A link that verified against an archive that is not there. Warned rather than logged as
                // routine: it means the store lost an object the platform is on the hook for, and the use
                // it just cost the person bought them nothing.
                logger.LogWarning(
                    "The data-export archive for package {PackageId} is missing from the store.", packageId);
                return Results.NotFound();
            }

            return Results.File(bytes, PrivacyExportArtifact.ContentType, FileName);
        }).AllowAnonymous();

        return app;
    }
}
