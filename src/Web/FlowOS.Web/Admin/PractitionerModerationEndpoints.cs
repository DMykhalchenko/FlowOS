// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Security;

namespace FlowOS.Web.Admin;

// #4859 — PractitionerProfile.Suspend()/SuspendPractitionerProfileCommand already existed in
// Domain/Application (the listability predicate everywhere — catalog, sitemap, /p/{slug} — already
// excludes anything but Status.Active, #3726), but nothing in the Web layer ever called them: the old
// /admin/practitioners screen was retired to a feed-cell redirect (#2543) with no moderation action
// taking its place. Without this, correcting a wrongly-public profile (a platform service account that
// went through onboarding) had no path but a direct production database write. PlatformAdmin, not a
// tenant policy: a PractitionerProfile is platform-owned (DEC-011 (only its InstructorAssignment part is DEC-031's)), not tenant-owned, matching
// AuthorizationPolicies.PlatformAdmin's own rule (#3553/#3567).
//
// #4888 — the by-id route above is the only one #4859 shipped, and the wrongly-public profile it exists
// to fix is discovered from the PUBLIC surface (a slug, e.g. /p/flowos-admin) — the profile's GUID is
// visible nowhere the operator already is, so exercising the fix meant a raw DB read to find the id
// first. That extra hop is exactly the kind of friction that leaves a shipped fix unused (the same
// two accounts were still public on 2026-09-01, one week after #4859 merged). The by-slug route takes
// the identifier the operator actually has.
internal static class PractitionerModerationEndpoints
{
    internal static IEndpointRouteBuilder MapPractitionerModerationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/practitioners")
            .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);

        group.MapPost("/{id:guid}/suspend", async (
            Guid id,
            SuspendPractitionerRequest request,
            HttpContext http,
            SuspendPractitionerProfileHandler handler,
            CancellationToken ct) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new SuspendPractitionerProfileCommand(
                        PractitionerProfileId.From(id), request.ReasonCode, OperatorContextFactory.From(http)),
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

        group.MapPost("/by-slug/{slug}/suspend", async (
            string slug,
            SuspendPractitionerRequest request,
            HttpContext http,
            IPractitionerProfileRepository repository,
            SuspendPractitionerProfileHandler handler,
            CancellationToken ct) =>
        {
            // #5229 — admin, not the anonymous surface, so a malformed handle is a mistake worth
            // naming rather than a silent 404. From() throws the domain code the caller already maps.
            var profile = await repository.FindBySlugAsync(PractitionerSlug.FromStored(slug), ct);
            if (profile is null)
                return Results.NotFound(new { error = "practitioner.profile_not_found" });

            try
            {
                var result = await handler.HandleAsync(
                    new SuspendPractitionerProfileCommand(profile.Id, request.ReasonCode, OperatorContextFactory.From(http)), ct);
                return Results.Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // #12075 — the exit from a suspension: Suspended → Draft, by id or by the slug the operator has. Same gate and error mapping as
        // /suspend above; a profile that is not suspended is a 400 naming why.
        group.MapPost("/{id:guid}/reinstate", async (
            Guid id,
            HttpContext http,
            ReinstatePractitionerProfileHandler handler,
            CancellationToken ct) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new ReinstatePractitionerProfileCommand(PractitionerProfileId.From(id), OperatorContextFactory.From(http)), ct);
                return Results.Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message == "practitioner.profile_not_found"
                    ? Results.NotFound(new { error = ex.Message })
                    : Results.BadRequest(new { error = ex.Message });
            }
        });

        group.MapPost("/by-slug/{slug}/reinstate", async (
            string slug,
            HttpContext http,
            IPractitionerProfileRepository repository,
            ReinstatePractitionerProfileHandler handler,
            CancellationToken ct) =>
        {
            var profile = await repository.FindBySlugAsync(PractitionerSlug.FromStored(slug), ct);
            if (profile is null)
                return Results.NotFound(new { error = "practitioner.profile_not_found" });

            try
            {
                var result = await handler.HandleAsync(
                    new ReinstatePractitionerProfileCommand(profile.Id, OperatorContextFactory.From(http)), ct);
                return Results.Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        return app;
    }
}

internal sealed record SuspendPractitionerRequest(string ReasonCode);
