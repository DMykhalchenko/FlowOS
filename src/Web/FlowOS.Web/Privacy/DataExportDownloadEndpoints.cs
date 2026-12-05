// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — <c>GET /privacy/export/{packageId}?token=…</c>, the landing page a delivery notification
/// links to, and <c>GET /privacy/export/{packageId}/download?token=…</c>, the one way the assembled
/// dossier is actually handed over.
/// </summary>
/// <remarks>
/// <para><b>Anonymous, and that is the design rather than a gap.</b> Possession of the token IS the claim
/// (<c>DataExportDeliveryLink</c>): the person may open the link from a mail client on a device they have
/// never signed in on, and a sign-in wall would refuse exactly the case the link exists for. The
/// confidentiality model is the three-part one ADR-0011 states and the owner ruling on #4539 restated — a
/// private bucket, a non-enumerable key, and an expiring, use-budgeted token.</para>
///
/// <para><b>Every refusal from the download route is one flat 404.</b> The aggregate distinguishes a
/// wrong token from an expired one from an exhausted one, deliberately, so the operator handling a
/// fallback can tell a stale link from a wrong one — and just as deliberately, that distinction is for
/// the log and never for the response. Rendering them apart would tell a guesser which half of their
/// guess was right, and would tell anyone holding a stale link that a package exists at all.</para>
///
/// <para><b>The use is spent before the bytes are read, not after.</b> That order costs a budgeted use on
/// a store read that then fails — the honest trade: the alternative serves the archive and only afterwards
/// records that it was served, so a crash between the two hands out an unbudgeted, uncounted copy of a
/// complete personal dossier.</para>
///
/// <para><b>The landing page exists so a click, not a fetch, spends a use (#6165).</b> The notification
/// still carries only the landing URL — the same one it always has — but that first GET no longer
/// touches the aggregate or the store at all: it renders a self-redirecting page and defers the actual
/// consuming request to <c>/download</c>. Enterprise mail gateways (Safe Links, Proofpoint and similar)
/// pre-fetch every link an HTML email carries — a bare GET, no script execution — to scan its content
/// before the recipient ever sees the message; against the old single-hop design that pre-fetch WAS a
/// real click, silently spending one of the five uses (or more, since the same tokenised link appears
/// twice in the rendered email — the CTA button and the auto-linkified plain-text URL) before the person
/// had opened anything. A scanner that only fetches and inspects the landing page's HTML never triggers
/// the script, so it spends nothing; a real browser executes the redirect immediately, so the human's own
/// experience is unchanged — still one click from the email.</para>
/// </remarks>
internal static class DataExportDownloadEndpoints
{
    private const string Prefix = "/privacy/export";

    // The name the person's browser saves it as. Not the storage reference: that is the opaque key the
    // bucket addresses bytes by, and putting it in a filename would publish it to every mail client,
    // download folder and screenshot the archive passes through.
    private const string FileName = "flowos-data-export.zip";

    /// <summary>The app-relative landing link a delivery notification carries.</summary>
    internal static string RouteFor(DataExportPackageId packageId, string token) =>
        $"{Prefix}/{packageId.Value}?token={Uri.EscapeDataString(token)}";

    /// <summary>The signed-in download of the person's own export (#12191); a plain link, never a Blazor route.</summary>
    internal static string OwnRouteFor(Guid packageId) => OwnRouteFor(packageId.ToString());

    private static string OwnRouteFor(string packageId) => $"/me{Prefix}/{packageId}/download";

    // The token is already percent-encoded via Uri.EscapeDataString, so its output contains only
    // unreserved characters (plus '%') — safe to place directly in an href attribute with no further
    // HTML-encoding, and never re-embedded as a JS string literal (the script reads it back off the DOM).
    private static string DownloadRouteFor(Guid packageId, string token) =>
        $"{Prefix}/{packageId}/download?token={Uri.EscapeDataString(token)}";

    private static string LandingPageHtml(string downloadUrl) => $"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>FlowOS — your data export</title>
        </head>
        <body>
        <p>Preparing your download…</p>
        <p><a id="flowos-export-download" href="{downloadUrl}">Download flowos-data-export.zip</a></p>
        <script>document.location.replace(document.getElementById('flowos-export-download').href);</script>
        </body>
        </html>
        """;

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
        // The landing page: never touches the aggregate or the store, so a link-scanner's prefetch of
        // this URL spends nothing (#6165). A missing token still 404s immediately — there is no download
        // link to build without one, and nothing about that check reaches the aggregate either.
        app.MapGet($"{Prefix}/{{packageId:guid}}", (Guid packageId, [FromQuery] string? token) =>
        {
            if (string.IsNullOrWhiteSpace(token))
                return Results.NotFound();

            return Results.Content(LandingPageHtml(DownloadRouteFor(packageId, token)), "text/html");
        }).AllowAnonymous();

        app.MapGet($"{Prefix}/{{packageId:guid}}/download", async (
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
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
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

        // #12191 — the person takes their own export in the app, signed in, with no token: the app reaches every
        // account whatever its key, the e-mail only one with a confirmed address. Same flat 404 for every refusal.
        app.MapGet(OwnRouteFor("{packageId:guid}"), async (
            Guid packageId,
            ClaimsPrincipal user,
            TakeOwnDataExportHandler take,
            IPrivacyExportStore store,
            TimeProvider time,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger(typeof(DataExportDownloadEndpoints).FullName!);

            if (!Guid.TryParse(user.FindFirst(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId)?.Value, out var actor))
                return Results.NotFound();

            string reference;

            try
            {
                reference = await take.HandleAsync(
                    new TakeOwnDataExportCommand(new PlatformActorId(actor), new DataExportPackageId(packageId), time.GetUtcNow()), ct);
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                logger.LogInformation(
                    "In-app data-export download refused for package {PackageId}: {Code}.", packageId, ex.Message);
                return Results.NotFound();
            }

            var bytes = await store.GetAsync(reference, ct);

            if (bytes is null)
            {
                logger.LogWarning(
                    "The data-export archive for package {PackageId} is missing from the store.", packageId);
                return Results.NotFound();
            }

            return Results.File(bytes, PrivacyExportArtifact.ContentType, FileName);
        }).RequireAuthorization();

        return app;
    }
}
