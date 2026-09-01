// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Security;

namespace FlowOS.Web.Admin;

// #4859 — PractitionerProfile.Suspend()/SuspendPractitionerProfileCommand already existed in
// Domain/Application (the listability predicate everywhere — catalog, sitemap, /p/{slug} — already
// excludes anything but Status.Active, #3726), but nothing in the Web layer ever called them: the old
// /admin/practitioners screen was retired to a feed-cell redirect (#2543) with no moderation action
// taking its place. Without this, correcting a wrongly-public profile (a platform service account that
// went through onboarding) had no path but a direct production database write. PlatformAdmin, not a
// tenant policy: a PractitionerProfile is platform-owned (DEC-003), not tenant-owned, matching
// AuthorizationPolicies.PlatformAdmin's own rule (#3553/#3567).
internal static class PractitionerModerationEndpoints
{
    internal static IEndpointRouteBuilder MapPractitionerModerationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/practitioners")
            .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);

        group.MapPost("/{id:guid}/suspend", async (
            Guid id,
            SuspendPractitionerRequest request,
            SuspendPractitionerProfileHandler handler,
            CancellationToken ct) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new SuspendPractitionerProfileCommand(PractitionerProfileId.From(id), request.ReasonCode),
                    ct);
                return Results.Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message == "practitioner.profile_not_found"
                    ? Results.NotFound(new { error = ex.Message })
                    : Results.BadRequest(new { error = ex.Message });
            }
        });

        return app;
    }
}

internal sealed record SuspendPractitionerRequest(string ReasonCode);
