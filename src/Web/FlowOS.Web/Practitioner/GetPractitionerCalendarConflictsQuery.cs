// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435) — READ-ONLY
// conflict surfacing: does a personal-calendar busy block overlap one of the practitioner's own
// Published/Pending (i.e. non-cancelled) sessions? Lives in Web because it composes Practitioner (busy
// blocks) and Scheduling (the practitioner's own commitments, via the existing GetTeacherCommitmentsQuery
// — no new Scheduling query type) — neither module may reference the other.
//
// SCOPE CUT (Q1, owner decision 2026-08-25, #4401/#4431): this surfaces a conflict indicator only. It
// never auto-cancels a session — hard booking-time enforcement is PractitionerAvailabilityGuard (#4480),
// a separate write-path guard, not this read.
//
// Reconciliation with #4479/#4480/#4486 (epic #4431 acceptance criterion 5, resolved #4488 — PARTIAL
// COMPOSE, owner decision 2026-08-26): HandleAsync (the practitioner's own view) deliberately stays
// composed on the raw GetPractitionerCalendarBusyBlocksHandler read, not on PractitionerAvailability —
// PractitionerAvailability.Ranges carries no attribution by design (RangesCarryNoAttributionField), so it
// cannot supply this view's Title/Start/End detail, and the practitioner already sees their own calendar's
// content elsewhere. HandleForStudioAsync (the studio-admin view, already only a bare Unavailable bool —
// no Title, no detail) instead composes on PractitionerAvailability (#4479) via
// IPractitionerAvailabilityRepository, now that #4486 wired #4401's pull-sync to actually populate it in
// production. That is the one surface epic AC4/AC5 care about — cross-studio tenant isolation and a single
// write-side truth — and the one that can be reconciled without a DTO shape change.
public sealed record GetPractitionerCalendarConflictsQuery(PlatformActorId ActorId, DateTimeOffset From, DateTimeOffset To);

// The practitioner's own view: which of their sessions conflict, and where — Title is the STUDIO's own
// class data (the practitioner already owns it), not personal-calendar content.
// #4952 — TenantId is nullable: a venue-less session has none.
// #4776 — BusyStartUtc/BusyEndUtc are the OVERLAPPING busy block's own bounds (not this session's), so the
// EventDetail banner can name the conflicting time instead of a bare "conflicts". Still no event title:
// PractitionerCalendarBusyBlock carries no content field to leak (privacy-by-construction, see
// GetPractitionerCalendarBusyBlocksQuery's own doc comment) — only the two timestamps it already exposes.
public sealed record PractitionerCalendarConflictDto(
    Guid SessionId, Guid? TenantId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    DateTimeOffset BusyStartUtc, DateTimeOffset BusyEndUtc);

// The studio-admin-facing view (DoD, #4435): only an "unavailable" indicator — no Title, no reason, no
// personal-event content of any kind, because none of those ever crossed into this DTO's shape at all.
public sealed record StudioCalendarConflictDto(Guid SessionId, Guid? TenantId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool Unavailable);

public sealed class GetPractitionerCalendarConflictsHandler
{
    private readonly GetPractitionerCalendarBusyBlocksHandler _busyBlocks;
    private readonly GetTeacherCommitmentsHandler _commitments;
    private readonly IPractitionerAvailabilityRepository _availability;

    public GetPractitionerCalendarConflictsHandler(
        GetPractitionerCalendarBusyBlocksHandler busyBlocks,
        GetTeacherCommitmentsHandler commitments,
        IPractitionerAvailabilityRepository availability)
    {
        _busyBlocks = busyBlocks;
        _commitments = commitments;
        _availability = availability;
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
            .Select(s => (Session: s, Busy: busy.FirstOrDefault(b => Overlaps(b, s))))
            .Where(x => x.Busy is not null)
            .Select(x => new PractitionerCalendarConflictDto(
                x.Session.Id, x.Session.TenantId, x.Session.Title, x.Session.StartUtc, x.Session.EndUtc,
                x.Busy!.Start, x.Busy.End))
            .ToList();
    }

    // The studio-admin view — filtered to ONE tenant (cross-tenant isolation, #4435 DoD / epic #4431 AC4:
    // an Unavailable range detected via one studio's session must never leak which OTHER studio caused it)
    // and reduced to the minimal shape a studio may ever see. Composed on PractitionerAvailability (#4488),
    // not the raw busy-block read: Overlaps returns a bare bool, so even this handler never learns WHICH
    // range matched, only whether one did — the same privacy boundary PractitionerAvailabilityGuard (#4480)
    // already enforces on the write side.
    public async Task<IReadOnlyList<StudioCalendarConflictDto>> HandleForStudioAsync(
        GetPractitionerCalendarConflictsQuery query, TenantId tenantId, CancellationToken cancellationToken)
    {
        var availability = await _availability.GetByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        if (availability is null)
            return [];

        var sessions = await _commitments
            .HandleAsync(new GetTeacherCommitmentsQuery(query.ActorId, query.From, query.To), cancellationToken)
            .ConfigureAwait(false);

        return sessions
            .Where(s => s.TenantId == tenantId.Value)
            .Where(s => availability.Overlaps(new TimeRange(s.StartUtc, s.EndUtc)))
            .Select(s => new StudioCalendarConflictDto(s.Id, s.TenantId, s.StartUtc, s.EndUtc, Unavailable: true))
            .ToList();
    }

    private static bool Overlaps(PractitionerCalendarBusyRange busy, FeedSlotDto session)
        => busy.Start < session.EndUtc && session.StartUtc < busy.End;
}
