// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// TRC-ICAL-FEED-001 (#4403) — the explicit cross-module contract Task C (the Web .ics endpoint) calls
// through, per docs/architecture/domain/integrations/ical-feed-blueprint.md. TenantIds is the actor
// scope: a single studio's own TenantId for a studio feed, or every TenantId the practitioner actively
// collaborates with for a practitioner feed — resolving PlatformActorId to that set is the caller's job
// (Integrations/Web), mirroring GetPractitionerCalendarQuery; Scheduling itself knows only TenantId.
public sealed record GetPublishedSessionsForFeedQuery(
    IReadOnlyList<TenantId> TenantIds,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetPublishedSessionsForFeedHandler
{
    // Blueprint error table: "Feed too large (> 500 sessions in window): Truncate to nearest 500,
    // newest first; log warning."
    private const int MaxFeedSize = 500;

    private readonly IScheduleSlotRepository _repository;
    private readonly ILogger<GetPublishedSessionsForFeedHandler> _logger;

    public GetPublishedSessionsForFeedHandler(
        IScheduleSlotRepository repository, ILogger<GetPublishedSessionsForFeedHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        GetPublishedSessionsForFeedQuery query,
        CancellationToken cancellationToken)
    {
        if (query.TenantIds.Count == 0)
            return [];

        // #6765 — a by-invitation session is in no public feed, whatever its IncludeInPublicFeed says.
        IReadOnlyList<ScheduleSlot> slots = [.. (await _repository
            .GetPublishedForFeedByTenantIdsAsync(query.TenantIds, query.From, query.To, cancellationToken)
            .ConfigureAwait(false)).Where(s => !s.ByInvitation)];

        if (slots.Count > MaxFeedSize)
        {
            _logger.LogWarning(
                "iCal public feed truncated: {TotalCount} published sessions in window exceeds the {MaxFeedSize} limit, keeping the newest",
                slots.Count, MaxFeedSize);

            slots = [.. slots
                .OrderByDescending(s => s.ScheduledRange.StartUtc)
                .Take(MaxFeedSize)
                .OrderBy(s => s.ScheduledRange.StartUtc)];
        }

        return [.. slots.Select(ScheduleSlotDto.From)];
    }
}
