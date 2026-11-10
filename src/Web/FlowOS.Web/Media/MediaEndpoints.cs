// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Web.Components;

namespace FlowOS.Web.Media;

/// <summary>
/// Through-app media serving (ADR-0011 §3). <c>GET /media/{reference}</c> derives the owner scope
/// from the opaque key, enforces the isolation contract via <see cref="MediaAccessPolicy"/>, and
/// only then streams bytes from <see cref="IMediaStore"/>. A scope mismatch or a missing rendition
/// both return 404 — bytes are never revealed just because the object exists, and the key stays
/// non-enumerable. Serving is through-app, so CSP stays <c>img-src 'self'</c> (no public origin).
/// </summary>
internal static class MediaEndpoints
{
    internal static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        // Platform-scoped assets (avatars, gallery) are public — allow anonymous so /p/{slug}
        // can render images without auth. The access policy enforces tenant isolation for
        // tenant-scoped assets regardless of authentication state (ADR-0011).
        var group = app.MapGroup("/media").AllowAnonymous();

        group.MapGet("/{reference}", async (
            string reference,
            string? variant,
            ClaimsPrincipal user,
            HttpContext http,
            MediaVariantResolver resolver,
            CancellationToken ct) =>
        {
            if (!MediaScope.TryFromKey(reference, out var owner))
                return Results.NotFound();

            if (!MediaAccessPolicy.IsReadable(owner, CurrentTenant(user)))
                return Results.NotFound();

            if (!TryParseVariant(variant, out var mediaVariant))
                return Results.NotFound();

            var content = await resolver.ResolveAsync(MediaRef.From(reference), mediaVariant, ct);
            if (content is null)
                return Results.NotFound();

            http.Response.Headers.CacheControl = CacheControlFor(owner.Kind);
            return Results.File(content.Bytes, content.ContentType);
        });

        return app;
    }

    // A key is minted fresh per upload and never reused, so the bytes behind one never change:
    // a public asset is immutable for a year and the CDN may keep it. A Tenant-scoped asset is
    // readable only with a matching tenant claim, so a shared cache must never hold it.
    internal const string PublicCacheControl = "public, max-age=31536000, immutable";
    internal const string PrivateCacheControl = "private, max-age=86400";

    internal static string CacheControlFor(MediaOwnerKind kind) =>
        kind is MediaOwnerKind.Tenant ? PrivateCacheControl : PublicCacheControl;

    private static TenantId? CurrentTenant(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(FlowClaimTypes.TenantIdSnakeCase)
            ?? user.FindFirstValue(FlowClaimTypes.TenantIdCamelCase);
        return TenantId.TryParse(raw, out var tenantId) ? tenantId : null;
    }

    private static bool TryParseVariant(string? variant, out MediaVariant mediaVariant)
    {
        if (string.IsNullOrWhiteSpace(variant))
        {
            mediaVariant = MediaVariant.Original;
            return true;
        }

        return Enum.TryParse(variant, ignoreCase: true, out mediaVariant) && Enum.IsDefined(mediaVariant);
    }
}
