// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;

namespace FlowOS.Web.Media;

// #12136 — a one-off operator command, no screen: POST with no body (or "delete": false) is the dry run and returns the
// count and the keys; "delete": true with a reason deletes them. On production only on the owner's word (AGENTS.md).
// The scan reads every database in the request, which can outlast Cloudflare's ~100 s request limit (a 524, and the
// aborted request cancels the scan): call it from the host, against the container's own port, not through the public URL.
internal static class PlatformMediaOrphanEndpoints
{
    internal static IEndpointRouteBuilder MapPlatformMediaOrphanEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/media/platform-orphans", async (
                PlatformMediaOrphanRequest? request,
                HttpContext http,
                PlatformMediaOrphanSweep sweep,
                ILogger<PlatformMediaOrphanSweep> logger,
                CancellationToken ct) =>
            {
                if (!OperatorContextFactory.TryFrom(http, out var @operator))
                    return Results.Forbid();

                try
                {
                    var report = await sweep.RunAsync(@operator!, request?.Delete == true, request?.Reason, ct);
                    return Results.Ok(report);
                }
                catch (InvalidOperationException ex) when (ex.Message.StartsWith("media.", StringComparison.Ordinal))
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
                catch (InvalidOperationException ex)
                {
                    // Anything from below (Npgsql, EF) is logged, not echoed: its text is not the operator's to read.
                    logger.LogError(ex, "Platform media orphan sweep failed");
                    return Results.Problem(title: "media.sweep_failed", statusCode: StatusCodes.Status500InternalServerError);
                }
            })
            .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);

        return app;
    }
}

internal sealed record PlatformMediaOrphanRequest(bool Delete, string? Reason);
