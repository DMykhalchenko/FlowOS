// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace FlowOS.Web.Telegram;

// #3016 — the first endpoint the Mini App's own token can call. Until this existed, the Mini App could
// authenticate and then do nothing: `AddJwtBearer` is registered as an ADDITIONAL scheme (the Identity
// cookie must stay the default so unauthenticated Blazor requests redirect to sign-in instead of being
// answered 403), and every API group used a bare `RequireAuthorization()`, which resolves against that
// default. A grep for JwtBearerDefaults/AuthenticationSchemes across the Web project returned nothing —
// so no route accepted the token at all.
//
// This opts in EXPLICITLY, for one route. That is the deliberate shape: making the bearer scheme
// acceptable everywhere would silently change the auth story of every existing endpoint, which is a far
// larger decision than "the Mini App can read its own bookings".
internal static class TelegramMiniAppReadEndpoints
{
    internal static IEndpointRouteBuilder MapTelegramMiniAppReadEndpoints(this IEndpointRouteBuilder app)
    {
        var linkedOnly = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            // The claim is present only for an ACTIVE binding (IssueTelegramMiniAppTokenHandler). An
            // unlinked session still receives a token — it needs one to learn that it is unlinked — and
            // this requirement is what stops that token being a key to anything.
            .RequireClaim(FlowClaimTypes.PlatformActorId)
            .Build();

        app.MapGet("/api/telegram/miniapp/me/commitments", async (
            ClaimsPrincipal principal,
            IStudentBookingClient bookings,
            CancellationToken ct) =>
        {
            // Both identities come from the TOKEN, never from the query string or a header: the token is
            // the only thing here whose signature we verified.
            if (!TryReadActor(principal, out var actorId) || !TryReadTenant(principal, out var tenantId))
                return Results.Unauthorized();

            var upcoming = await bookings.GetUpcomingBookingsAsync(actorId, ct).ConfigureAwait(false);

            return Results.Ok(ForTenant(upcoming, tenantId));
        }).RequireAuthorization(linkedOnly);

        return app;
    }

    // A student's bookings are cross-tenant BY DESIGN (#2017) — the student feed deliberately spans
    // studios. A Mini App is launched from ONE studio's bot, so returning that whole span here would tell
    // this studio's bot what the person booked at a competitor: a disclosure nobody asked for, produced
    // by reusing a read that is correct in its own context.
    //
    // Extracted from the endpoint lambda so the filter can be asserted rather than eyeballed — a rule
    // that decides what one tenant may see about another should not live where no test can reach it.
    //
    // The Confirmed check and the ordering RESTATE what GetUpcomingBookingsAsync already does, and that
    // is deliberate rather than leftover: this is a trust boundary, and a boundary that assumes its
    // caller's filtering is a boundary that fails silently the day that caller's contract widens. The
    // cost is one predicate; the alternative is a cross-tenant read depending on an upstream promise
    // nothing here enforces. (Raised as possible redundancy in security review — recorded, not removed.)
    internal static IReadOnlyList<MiniAppCommitmentDto> ForTenant(
        IReadOnlyList<EnrichedBookingDto> bookings, Guid tenantId) =>
        bookings
            .Where(b => b.TenantId == tenantId)
            .Where(b => b.Status == BookingStatus.Confirmed.ToString())
            .OrderBy(b => b.StartUtc)
            .Select(b => new MiniAppCommitmentDto(b.SlotId, b.SlotTitle, b.StartUtc, b.EndUtc))
            .ToList();

    private static bool TryReadActor(ClaimsPrincipal principal, out PlatformActorId actorId)
    {
        actorId = default;
        var raw = principal.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        if (raw is null || !Guid.TryParse(raw, out var guid))
            return false;

        actorId = new PlatformActorId(guid);
        return true;
    }

    private static bool TryReadTenant(ClaimsPrincipal principal, out Guid tenantId)
    {
        tenantId = default;
        var raw = principal.FindFirst("tenant_id")?.Value;
        return raw is not null && Guid.TryParse(raw, out tenantId);
    }

    // Deliberately small: what the Mini App needs to render «Актуальне» and nothing more. No booking id,
    // no client id, no status — a read surface that returns more than the screen shows is a disclosure
    // waiting for a second caller.
    internal sealed record MiniAppCommitmentDto(Guid SlotId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc);
}
