// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Integrations;

// TRC-ICAL-FEED-001 (#4405) — the unauthenticated .ics adapter named by
// docs/architecture/domain/integrations/ical-feed-blueprint.md "URL structure". Composition-only: it
// resolves the token to an actor (Integrations or Practitioner, whichever owns it), expands that actor
// to the TenantIds Scheduling understands, calls the existing cross-module query contract (#4403), and
// hands the result to IcalFeedRenderer for the one privacy-stripping pass. No domain or application
// logic lives here beyond that composition.
internal static class IcalFeedEndpoints
{
    private static readonly TimeSpan LookBack = TimeSpan.FromDays(7);
    private static readonly TimeSpan LookAhead = TimeSpan.FromDays(90);

    internal static IEndpointRouteBuilder MapIcalFeedEndpoints(this IEndpointRouteBuilder app)
    {
        // ical-feed-blueprint.md "URL structure" — no Authorization header required or accepted; this is
        // a public endpoint by design, not an oversight.
        app.MapGet("/feeds/ical/{token}.ics", HandleAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> HandleAsync(
        string token,
        GetTenantFeedTokenByValueHandler tenantTokenHandler,
        GetPractitionerFeedTokenByValueHandler practitionerTokenHandler,
        GetCollaborationsByActorHandler collaborationsHandler,
        GetOwnPractitionerProfileHandler profileHandler,
        ITenantRepository tenantRepository,
        GetPublishedSessionsForFeedHandler sessionsHandler,
        IHallRepository hallRepository,
        ILogger<IcalFeedEndpointsMarker> logger,
        CancellationToken ct)
    {
        FeedTokenValue tokenValue;
        try
        {
            tokenValue = FeedTokenValue.From(token);
        }
        catch (InvalidOperationException)
        {
            // Not a validly-shaped token at all — same subscriber-facing outcome as "valid shape, no
            // matching row" (ical-feed-blueprint.md "Error and degraded-state handling").
            return Results.NotFound();
        }

        IReadOnlyList<TenantId> tenantIds;
        string calendarName;

        var tenantId = await tenantTokenHandler
            .HandleAsync(new GetTenantFeedTokenByValueQuery(tokenValue), ct)
            .ConfigureAwait(false);

        if (tenantId is not null)
        {
            var tenant = await tenantRepository.FindAsync(tenantId.Value, ct).ConfigureAwait(false);
            if (tenant is null)
                return Results.NotFound();

            tenantIds = [tenantId.Value];
            calendarName = tenant.Name;
        }
        else
        {
            var actorId = await practitionerTokenHandler
                .HandleAsync(new GetPractitionerFeedTokenByValueQuery(tokenValue), ct)
                .ConfigureAwait(false);

            if (actorId is null)
                return Results.NotFound();

            var collaborations = await collaborationsHandler
                .HandleAsync(new GetCollaborationsByActorQuery(actorId.Value), ct)
                .ConfigureAwait(false);

            tenantIds = collaborations
                .Where(c => c.Status == "Active")
                .Select(c => new TenantId(c.TenantId))
                .ToList();

            var profile = await profileHandler
                .HandleAsync(new GetOwnPractitionerProfileQuery(actorId.Value), ct)
                .ConfigureAwait(false);

            calendarName = profile?.DisplayName ?? "FlowOS";
        }

        var now = DateTimeOffset.UtcNow;
        IReadOnlyList<ScheduleSlotDto> sessions;
        try
        {
            sessions = await sessionsHandler
                .HandleAsync(new GetPublishedSessionsForFeedQuery(tenantIds, now - LookBack, now + LookAhead), ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // ical-feed-blueprint.md "Error and degraded-state handling": the session store being
            // unavailable is the client's cue to retry on its own poll schedule, not a 500 that looks
            // like a broken feed.
            logger.LogWarning(ex, "iCal public feed: session store unavailable while resolving token");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        // #4952 — a venue-less session has no tenant to resolve halls under.
        var hallNameByHallId = new Dictionary<Guid, string>();
        foreach (var sessionTenantId in sessions.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            var halls = await hallRepository
                .GetByTenantAsync(new TenantId(sessionTenantId), ct)
                .ConfigureAwait(false);
            foreach (var hall in halls)
                hallNameByHallId[hall.Id.Value] = hall.Name;
        }

        var document = IcalFeedRenderer.Render(calendarName, sessions, hallNameByHallId);
        return Results.Text(document, "text/calendar", System.Text.Encoding.UTF8);
    }
}

// A generic ILogger<T> anchor — no state, exists only to give the injected logger a stable category.
internal sealed class IcalFeedEndpointsMarker;
