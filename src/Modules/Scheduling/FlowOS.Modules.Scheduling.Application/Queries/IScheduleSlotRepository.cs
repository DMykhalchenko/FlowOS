// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IScheduleSlotRepository
{
    Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken);
    // Cross-tenant by-id lookup (event detail opened from a platform-scoped feed).
    Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);

    // Resolve a known SET of slots in one round-trip (#2517). A caller holding N slot ids — a feed cell
    // projecting another module's rows, which carry a SlotId but never a class title — would otherwise
    // issue N FindAsync calls on a circuit-scoped DbContext. Mirrors IClientRepository.GetByIdsAsync (#2506).
    Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken);
    // The «Заняття» cell's window (#2532): every slot of the tenant starting in [from, to], ANY status —
    // including DRAFT, which is the point. A draft class is invisible in the feed today (GetHostFeedQuery
    // returns booking-open slots that have an instructor), so the studio cannot see the classes it has not
    // opened yet. Status must not be filtered here: it marks the row, it does not select it.
    Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // TRC-ICAL-FEED-001 (#4403) — the iCal public feed's read: BookingOpen AND IncludeInPublicFeed=true
    // only, across the given tenant scope (a single studio, or every studio a practitioner collaborates
    // with — the caller resolves that set; Scheduling knows only TenantId). Truncation to the newest 500
    // per the blueprint's error table is the caller's concern, not the repository's.
    Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // #3752 — the public studio directory's listability check needs only the SET of candidate tenants
    // with a booking-open slot in the window, not the slots themselves. Mirrors
    // IContentPageRepository.ListTenantIdsWithPublishedPageAsync (#3610): a Distinct projection, no
    // tracking, no ordering — the shape the caller actually needs instead of every matching aggregate.
    Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Used by the student feed: open slots taught by the given instructor roster entries.
    Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Teacher «Актуальне» commitments (#2100): ALL non-cancelled slots led by the given instructor roster
    // entries in the range — past attended + future scheduled, not just the forward booking-open ones.
    Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // #6294 — the Teacher facet's «Бронювання»/«Черга»: every slot starting in [from, to], ANY status, that
    // the actor OWNS (SlotOwner.Practitioner — venue-less and hoteling classes, DEC-119/DEC-094) or LEADS
    // (one of their linked roster entries is the instructor). Cancelled included, unlike the method above:
    // the cell shows every booking of the class, and a cancelled class's bookings are what the teacher is
    // asked about. Cross-tenant by design — the owner/instructor match is the scope, never the tenant.
    Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // DEC-373 / #8265 — the teacher's own drafts of a request to a foreign studio (owner the teacher, organiser a HostStudio, status Draft), newest saved first, WITH the ones
    // that have no time yet — a window read cannot return those. A draft is tenant-less, so the actor alone is the scope: only its author's id ever matches.
    Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken cancellationToken);
    // Cross-tenant platform discovery: all BookingOpen slots in the window regardless of tenant.
    Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // All non-cancelled slots for the tenant in the given range (host day-view calendar).
    Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // #3352 — availability check: non-cancelled tenant slots whose TimeRange overlaps [startUtc, endUtc)
    // AND either use the same hall or (when instructorId is given) are led by the same instructor. Used
    // to refuse a create/edit that would double-book a hall or an instructor. excludeSlotId lets an edit
    // ignore its own row (it would otherwise always "conflict" with itself).
    // ADR-0029 / #8799 — serialises every decision about ONE hall of ONE studio with the Leasing side, which confirms hall rentals under
    // the same lock (BuildingBlocks HallWindowLock). "No other class overlaps this window" is a read followed by a write; call this
    // BEFORE that read. Held until SaveChangesAsync commits; reentrant for the same unit of work. A repository with no such lock
    // (the in-memory fakes) inherits this no-op.
    Task LockHallWindowAsync(TenantId tenantId, HallId hallId, CancellationToken cancellationToken) => Task.CompletedTask;

    // flowos-ops#2731 — the lock above opens a transaction that only SaveChangesAsync ends. A unit of work that fails BEFORE it saves (the
    // guard's own refusal, a database error) would otherwise leave that transaction open on the scoped context for the rest of the scope,
    // and the next thing to begin one on it throws. Ends the transaction the lock opened, without committing; a no-op when it opened none.
    Task ReleaseHallWindowLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(
        TenantId tenantId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        // #4952 — nullable: SlotAvailabilityGuard skips this call entirely for a tenant-less slot, but a
        // tenant-owned, venue-less (off-site) slot can still reach here with no hall to check against.
        HallId? hallId,
        StudioInstructorId? instructorId,
        ScheduleSlotId? excludeSlotId,
        CancellationToken cancellationToken);
    // #4750 — the scoped-delete guard: refuse removing a StudioInstructor still referenced by a slot,
    // so InstructorId never orphans. Any status counts (a Cancelled slot still names its instructor).
    Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken cancellationToken);
    // #7436 / DEC-258 D23-L4 — the classes an archive would orphan: open for booking, paused or on alarm, and starting after fromUtc — exactly the classes ScheduleSlot.ReplaceLeader can hand over (a draft is nobody's class; a class that has begun is Attendance's) — led by this instructor. The archive is refused while there are any.
    // #7443 — the classes themselves (tracked), for handing them to another leader in one unit of work.
    Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken);
    // #7443 — what each leader of the tenant still leads (the «веде N занять» line of the leaders list): one entry per instructor with at least one class.
    Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken cancellationToken);
    Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken);
    // #7341 / DEC-222 — the owner's non-cancelled ONLINE classes whose start falls in [fromUtc, toUtc): what the weekly online quota counts.
    // Any status but Cancelled counts, a Draft too: a draft is a class its owner has already decided to hold.
    // `excludeSlotId` leaves one class out of the count: the draft being opened is already counted and must not be counted against itself (#7905).
    Task<int> CountOnlineByOwnerAsync(
        SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken, ScheduleSlotId? excludeSlotId = null);
    Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken);
    // Only a never-published draft is ever removed (a request draft once it has been sent); a slot that has been announced is cancelled, not deleted.
    Task RemoveAsync(ScheduleSlot slot, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
