// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;

namespace FlowOS.Web.Media;

// #12136 — a one-off operator command, no screen: POST with no body (or "delete": false) is the dry run and returns the
// count and the keys; "delete": true with a reason deletes them. On production only on the owner's word (AGENTS.md).
internal static class PlatformMediaOrphanEndpoints
{
    internal static IEndpointRouteBuilder MapPlatformMediaOrphanEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/media/platform-orphans", async (
                PlatformMediaOrphanRequest? request,
                HttpContext http,
                PlatformMediaOrphanSweep sweep,
                CancellationToken ct) =>
            {
                if (!OperatorContextFactory.TryFrom(http, out var @operator))
                    return Results.Forbid();

                try
                {
                    var report = await sweep.RunAsync(@operator!, request?.Delete == true, request?.Reason, ct);
                    return Results.Ok(report);
                }
                catch (InvalidOperationException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            })
            .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);

        return app;
    }
}

internal sealed record PlatformMediaOrphanRequest(bool Delete, string? Reason);
