// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// TRC-TBD-SCHEDULING-AVAILABILITY (#4479) — one practitioner's cross-studio Unavailable calendar. Feature 1
// of epic #4431: gives Scheduling a first-class Availability concept #4401's pull-sync can write to, so a
// personal-calendar busy block becomes a real Unavailable range instead of only a read-only composition.
//
// IPlatformOwned, not ITenantOwned — a stated design decision, not an oversight of the "every entity is
// ITenantOwned" rule (AGENTS.md → Development Rules). Every existing Scheduling aggregate (Hall,
// RecurringSchedule, ScheduleSlot, StudioInstructor) is tenant-scoped, but a practitioner collaborates
// across studios (#1904), and one Google Calendar busy block must read as Unavailable to every studio that
// practitioner is booked with — not to one. Non-overlap is therefore enforced per PractitionerId ACROSS
// every tenant, which a tenant-scoped row could never do. This follows the precedent #4399/#4401 already
// set for the identical cross-studio problem (PractitionerIntegration, PractitionerCalendarBusyBlock — both
// IPlatformOwned) rather than inventing a new one.
//
// Deliberately placed in the SCHEDULING module (not Practitioner): #4480 (booking-time enforcement, the
// only reader this epic plans) lives in Scheduling, and cross-module reads are forbidden (AGENTS.md →
// Architecture Rules) — putting the aggregate where its one real consumer lives avoids inventing a
// cross-module contract for a query that does not exist yet.
//
// Ranges carry no source, reason, or title — reusing Scheduling's own TimeRange VO, not a bespoke type —
// matching PractitionerCalendarBusyBlock's privacy shape: there is nothing here that could leak which
// studio session or personal-calendar event caused a range (epic acceptance criterion 4). See
// PractitionerAvailabilityTests.RangesCarryNoAttributionField for the enforcement.
public sealed class PractitionerAvailability : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PractitionerAvailabilityId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    // Whole-list replacement, not an owned collection with per-row identity: mirrors Hall.DisciplinesWelcomed
    // (jsonb conversion) rather than OwnsMany — TimeRange is a `readonly record struct`, and EF owned-entity
    // collections require a reference type (see ConsumedVisit's own remarks on that exact trap). Ranges have
    // no need for a DB-level unique constraint; the non-overlap invariant is enforced here, in the aggregate.
    public IReadOnlyList<TimeRange> Ranges { get; private set; } = [];
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private PractitionerAvailability() { }

    private PractitionerAvailability(PractitionerAvailabilityId id, PlatformActorId actorId, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public static PractitionerAvailability Create(PlatformActorId actorId)
    {
        var now = DateTimeOffset.UtcNow;
        return new PractitionerAvailability(PractitionerAvailabilityId.New(), actorId, now);
    }

    // Window-replace, not append: mirrors IPractitionerCalendarBusyBlockRepository.ReplaceWindowAsync
    // (#4435) — every existing range inside [windowStartUtc, windowEndUtc) is superseded by `freshRanges`
    // in one unit, so a block Google no longer reports (the personal event was deleted/moved) disappears
    // on the next pull-sync rather than accumulating forever, and a redelivered/overlapping sync run never
    // double-counts the same interval. Idempotent under repeated pull-sync for the same window.
    public void ReplaceRangesInWindow(
        DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, IReadOnlyList<TimeRange> freshRanges, DateTimeOffset nowUtc)
    {
        if (windowEndUtc <= windowStartUtc)
            throw new InvalidOperationException("scheduling.availability_invalid_window");

        foreach (var range in freshRanges)
        {
            if (!range.IsValid())
                throw new InvalidOperationException("scheduling.availability_invalid_range");

            if (range.StartUtc < windowStartUtc || range.EndUtc > windowEndUtc)
                throw new InvalidOperationException("scheduling.availability_range_outside_window");
        }

        EnsureNonOverlapping(freshRanges);

        // Mirrors IPractitionerCalendarBusyBlockRepository.ReplaceWindowAsync's own delete condition
        // (StartUtc >= windowStart && EndUtc <= windowEnd, i.e. fully contained): only a range wholly
        // inside the window is superseded. A range merely overlapping the window's edge is retained,
        // since a fresh range can never itself extend past the window (checked above) and so cannot be
        // its replacement.
        var retained = Ranges.Where(r => r.StartUtc < windowStartUtc || r.EndUtc > windowEndUtc).ToList();
        var merged = retained.Concat(freshRanges).ToList();

        // Defensive: a retained range abutting the window boundary plus a fresh range at that same edge
        // could still overlap even though each side was checked on its own.
        EnsureNonOverlapping(merged);

        Ranges = merged;

        foreach (var range in freshRanges)
            AddDomainEvent(new AvailabilityBlockRecorded(ActorId, range.StartUtc, range.EndUtc, nowUtc));

        Touch(nowUtc);
    }

    // #4480 — the one question booking-time enforcement is allowed to ask this aggregate: does this
    // range collide with an Unavailable one? A bool return is the privacy boundary itself, not merely a
    // convenience — Ranges carries no attribution to begin with (see the type-level comment), but even a
    // caller with the full list in hand must not be the one deciding "overlap" and thereby able to expose
    // which range matched. Answering yes/no here keeps that decision, and the data behind it, on this side.
    public bool Overlaps(TimeRange range) => Ranges.Any(range.Overlaps);

    private static void EnsureNonOverlapping(IReadOnlyList<TimeRange> ranges)
    {
        var ordered = ranges.OrderBy(r => r.StartUtc).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].StartUtc < ordered[i - 1].EndUtc)
                throw new InvalidOperationException("scheduling.availability_range_overlap");
        }
    }

    private void Touch(DateTimeOffset nowUtc) => UpdatedAtUtc = nowUtc;

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
