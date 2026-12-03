// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IWaitlistRepository
{
    Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);

    // DEC-282 (#8781) — the same lookup for either subject. A client's is the lookup above; an actor's has no default on purpose: a double that
    // is asked about an actor without implementing this fails loudly instead of answering «nobody queued».
    Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => subject.Kind == BookingSubjectKind.Client
            ? FindQueuedAsync(tenantId, subject.AsClientId(), slotId, cancellationToken)
            : throw new NotSupportedException("FindQueuedAsync(BookingSubject) must be implemented for a PlatformActor subject.");
    // DEC-282 (#8781) — the subject's entry that holds an OFFER (Promoted) for the slot, if any: an actor who books the seat they were offered is the
    // acceptance, and nothing else finds that entry. No default, for the reason FindQueuedAsync(BookingSubject) has none.
    Task<WaitlistEntry?> FindPromotedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => throw new NotSupportedException("FindPromotedAsync(BookingSubject) must be implemented.");

    Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);

    // The entry already promoted for this cancelled booking, if any — one freed seat is answered once
    // (#2575). Backed by a unique index, so a concurrent double-promotion is refused by the database
    // rather than by a check that races with itself.
    Task<WaitlistEntry?> FindPromotedForBookingAsync(
        TenantId tenantId, BookingId cancelledBookingId, CancellationToken cancellationToken);

    // The «Черга» cell's window (#2517): every waitlist entry joined in [from, to], ANY status, across all
    // clients and all slots. Nothing here answered "who is waiting, and for what?" before — you could find
    // ONE entry if you already knew both the client and the slot, or the queue for a slot you had already
    // chosen. Status must not be filtered: it is what places the row on the cell's axis.
    Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #6294 — the Teacher facet's «Черга»: every entry of the given slots, ANY status. Cross-tenant by
    // design, same reasoning as IBookingRepository.GetBySlotIdsAsync — a teacher's slots span studios, a
    // SlotId is globally unique, and the caller's slot set (the classes the teacher owns or leads) IS the
    // scope. Never pass ids the caller has not already scoped to the viewer.
    Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken);

    // #8147 — the entries a PERSON is queued in, across studios: the student's own «у черзі». Only `Queued` ones. Cross-tenant by design, the way
    // IBookingRepository.GetByClientAcrossTenantsAsync is: a ClientId is the person's per-studio CRM client, and the caller's clients — resolved from the
    // actor, never typed in — ARE the scope. Never pass ids the caller has not already resolved from the viewer.
    Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken cancellationToken);

    // #8762 layer 13 (DEC-282) — the entries a PERSON is queued in AS AN ACTOR (a practitioner's hall, no studio client), across tenants: `Queued` ones only. The actor is the
    // viewer's own id, never typed in. No default, for the reason FindQueuedAsync(BookingSubject) has none.
    Task<IReadOnlyList<WaitlistEntry>> GetQueuedByActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetQueuedByActorAcrossTenantsAsync must be implemented.");

    // #12078 — every entry of one subject, ANY status: what a merge moves. A client's within its studio; an actor's across tenants (a person waits
    // in many halls). No defaults that answer «nothing», for the reason FindQueuedAsync(BookingSubject) has none.
    Task<IReadOnlyList<WaitlistEntry>> GetAllByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetAllByClientAsync must be implemented.");
    Task<IReadOnlyList<WaitlistEntry>> GetAllByActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetAllByActorAcrossTenantsAsync must be implemented.");

    Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task AddAsync(WaitlistEntry entry, CancellationToken cancellationToken);
    // Every promotion whose two-hour window has run out, across all tenants (#2602). Cross-tenant on
    // purpose: the caller is a background job, which belongs to no tenant and must not be given one — a
    // job that had to be told which studio to look at would be a job that silently skips the studios
    // nobody remembered to list.
    Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    // Saves a promotion, returning FALSE when the database refused it because that seat was already
    // answered — the unique index on (TenantId, PromotedForBookingId) doing its job against a racing
    // drain that passed the same pre-check (#2575).
    //
    // It exists as its own method because the losing writer must not poison what comes next: the drain
    // gives a whole batch of messages ONE DI scope, so a rejected entry left tracked as Modified would
    // be re-flushed by the next unrelated cancellation's save, and fail it too, and the next — turning
    // one refused promotion into a batch of events that die unhandled and seats that are never offered
    // to anyone. The implementation restores the entry to its stored state before returning, so the
    // shared context is clean. EF's exception types stay in Infrastructure, where they belong.
    Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken cancellationToken);
}
