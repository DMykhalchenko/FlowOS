// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Practitioner;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435) — READ-ONLY
// conflict surfacing: does a personal-calendar busy block overlap one of the practitioner's own
// Published/Pending (i.e. non-cancelled) sessions? Lives in Web because it composes Practitioner (busy
// blocks) and Scheduling (the practitioner's own commitments, via the existing GetTeacherCommitmentsQuery
// — no new Scheduling query type) — neither module may reference the other.
//
// SCOPE CUT (Q1, owner decision 2026-08-25, #4401/#4431): this surfaces a conflict indicator only. It
// never writes an Unavailable range into Scheduling (no AvailabilityAggregate exists there today) and
// never auto-cancels a session — booking-time enforcement is deferred to epic #4431.
//
// Reconciliation with #4479/#4480 (epic acceptance criterion 5): this still composes on the raw
// GetPractitionerCalendarBusyBlocksHandler read, NOT on #4479's PractitionerAvailability aggregate —
// deliberately, not a divergence. #4480's booking-time enforcement (PractitionerAvailabilityGuard) reads
// PractitionerAvailability, but nothing writes to it yet: wiring #4401's pull-sync to call
// UpdateAvailabilityBlocksCommand is its own tracked follow-up task in epic #4431, out of #4480's scope.
// Until that wiring lands, PractitionerAvailability holds no data, so #4480's guard never blocks the
// enforcement path either — there is no live divergence between this indicator and that guard today,
// only two readers of a model one of which (this query) is not yet populated. Re-review this comment
// once the sync-wiring task exists: at that point this query should compose on PractitionerAvailability
// directly instead of the raw busy-block read, so there is exactly one write-side truth.
public sealed record GetPractitionerCalendarConflictsQuery(PlatformActorId ActorId, DateTimeOffset From, DateTimeOffset To);

// The practitioner's own view: which of their sessions conflict, and where — Title is the STUDIO's own
// class data (the practitioner already owns it), not personal-calendar content.
public sealed record PractitionerCalendarConflictDto(Guid SessionId, Guid TenantId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

// The studio-admin-facing view (DoD, #4435): only an "unavailable" indicator — no Title, no reason, no
// personal-event content of any kind, because none of those ever crossed into this DTO's shape at all.
public sealed record StudioCalendarConflictDto(Guid SessionId, Guid TenantId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool Unavailable);

public sealed class GetPractitionerCalendarConflictsHandler
{
    private readonly GetPractitionerCalendarBusyBlocksHandler _busyBlocks;
    private readonly GetTeacherCommitmentsHandler _commitments;

    public GetPractitionerCalendarConflictsHandler(GetPractitionerCalendarBusyBlocksHandler busyBlocks, GetTeacherCommitmentsHandler commitments)
    {
        _busyBlocks = busyBlocks;
        _commitments = commitments;
    }

    // The practitioner's own view — every conflicting session across every studio they collaborate with.
    public async Task<IReadOnlyList<PractitionerCalendarConflictDto>> HandleAsync(
        GetPractitionerCalendarConflictsQuery query, CancellationToken cancellationToken)
    {
        var busy = await _busyBlocks
            .HandleAsync(new GetPractitionerCalendarBusyBlocksQuery(query.ActorId, query.From, query.To), cancellationToken)
            .ConfigureAwait(false);

        if (busy.Count == 0)
            return [];

        var sessions = await _commitments
            .HandleAsync(new GetTeacherCommitmentsQuery(query.ActorId, query.From, query.To), cancellationToken)
            .ConfigureAwait(false);

        return sessions
            .Where(s => busy.Any(b => Overlaps(b, s)))
            .Select(s => new PractitionerCalendarConflictDto(s.Id, s.TenantId, s.Title, s.StartUtc, s.EndUtc))
            .ToList();
    }

    // The studio-admin view — filtered to ONE tenant (cross-tenant isolation, #4435 DoD: a busy block
    // detected via one studio's session must never leak which OTHER studio caused it) and reduced to the
    // minimal shape a studio may ever see.
    public async Task<IReadOnlyList<StudioCalendarConflictDto>> HandleForStudioAsync(
        GetPractitionerCalendarConflictsQuery query, TenantId tenantId, CancellationToken cancellationToken)
    {
        var conflicts = await HandleAsync(query, cancellationToken).ConfigureAwait(false);

        return conflicts
            .Where(c => c.TenantId == tenantId.Value)
            .Select(c => new StudioCalendarConflictDto(c.SessionId, c.TenantId, c.StartUtc, c.EndUtc, Unavailable: true))
            .ToList();
    }

    private static bool Overlaps(PractitionerCalendarBusyRange busy, FeedSlotDto session)
        => busy.Start < session.EndUtc && session.StartUtc < busy.End;
}
