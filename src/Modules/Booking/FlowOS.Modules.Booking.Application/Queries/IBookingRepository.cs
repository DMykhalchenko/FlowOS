// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IBookingRepository
{
    Task<BookingAggregate?> FindAsync(BookingId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId tenantId, ClientId clientId, int skip, int take, CancellationToken cancellationToken);
    // The «Бронювання» cell (#2536, #6294): every booking of the given slots, any status, either subject
    // kind. Status marks the row (and decides whether it can still be cancelled); it does not select which
    // rows exist. The cell windows on the CLASS time, which Booking cannot see — Scheduling picks the slots
    // (the studio's, or the ones a teacher owns or leads) and this reads their bookings.
    // Cross-tenant BY DESIGN, like CountConfirmedForSlotsAsync below: a SlotId is globally unique, so the
    // caller's slot set IS the scope. A teacher's slots span studios and venue-less classes, which have no
    // tenant to filter on. Never pass ids the caller has not already scoped to the viewer.
    Task<IReadOnlyList<BookingAggregate>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken);

    // #7921 / DEC-362 — the walk-in bookings still Confirmed that were confirmed in [fromUtc, toUtc], for the clock that asks the host to mark one nobody marked. Cross-tenant BY
    // DESIGN: a sweep covers every space. Default member so the many test fakes stay unchanged; the real repository answers.
    Task<IReadOnlyList<BookingAggregate>> GetConfirmedWalkInsConfirmedBetweenAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetConfirmedWalkInsConfirmedBetweenAsync must be implemented by the real repository.");

    // #7921 — bookings by id, whatever their status or tenant, for the same clock to learn which of its open items were cancelled. Ids it already holds: they are the scope.
    Task<IReadOnlyList<BookingAggregate>> GetByIdsAsync(IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetByIdsAsync must be implemented by the real repository.");

    // #9907 — the bookings of ONE tenant that were admitted on a studio membership, whatever their status, for the membership sheet's «Заплановано» (the Confirmed ones whose class
    // has not started). Scoped by the tenant, so a membership id of another studio answers nothing. Default member so the test fakes stay unchanged; the real repository answers.
    Task<IReadOnlyList<BookingAggregate>> GetByMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetByMembershipAsync must be implemented by the real repository.");

    Task<int> CountByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);

    // Cross-tenant by design (#2017) — a student's own bookings span studios; the relationship
    // graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033). Self-service only:
    // scoped by the caller's own ClientId, never used for cross-tenant listing of OTHER clients.
    Task<IReadOnlyList<BookingAggregate>> GetByClientAcrossTenantsAsync(ClientId clientId, CancellationToken cancellationToken);

    // #9981 — the request time and stored attribution of every booking requested in [from, to), for the first-touch counts.
    // tenant null = every tenant, BY DESIGN (the operator's platform-wide read); a tenant narrows to its own bookings. Two columns,
    // no booking aggregate loaded, nothing identifying leaves the repository.
    Task<IReadOnlyList<BookingAttributionRow>> GetAttributionRowsAsync(TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    // #9982 / D52-V2a — the same two columns for the bookings of SPECIFIC classes: a teacher's own classes, wherever they are held. The caller (the Web host, which can read Scheduling) names the slots; nothing here knows whose they are.
    Task<IReadOnlyList<BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task<int> CountConfirmedByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);

    // #3257 — the SlotIds of a client's CONFIRMED bookings in THIS tenant, for per-discipline trial
    // eligibility. Tenant-scoped by design (Feature A #3238; cross-studio is Feature C). Booking cannot
    // join to Scheduling, so the Web host resolves each slot's discipline and checks for a prior booking
    // in the class's discipline.
    Task<IReadOnlyList<SlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);
    Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);

    // DEC-282 (#8781) — the same question for a waitlist subject: an actor's booking under the hall's tenant (DEC-276) is matched by kind as well, so a client
    // and an actor never answer for one another.
    Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => subject.Kind == BookingSubjectKind.Client
            ? HasActiveBookingForSlotAsync(tenantId, subject.AsClientId(), slotId, cancellationToken)
            : throw new NotSupportedException("HasActiveBookingForSlotAsync(BookingSubject) must be implemented for a PlatformActor subject.");
    Task<int> CountConfirmedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);

    // #5159 — the venue-less (PlatformActor-subject) counterpart to HasActiveBookingForSlotAsync. No
    // TenantId parameter: a venue-less booking has none, and Subject.Kind == PlatformActor already
    // narrows the match to this axis (mirrors GetByClientAcrossTenantsAsync's own reasoning). The DB-level
    // backstop (ux_bookings_active_actor_slot, BookingRepository.SaveChangesAsync) still owns the race;
    // this is the same check-first half CreateBookingHandler already runs for the Client-subject path.
    Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, SlotId slotId, CancellationToken cancellationToken);

    // #6092, DEC-137 §4 — every venue-less (PlatformActor-subject) booking owned by a given actor,
    // for the account-merge re-point. No TenantId parameter, same reasoning as
    // HasActiveBookingForSlotByActorAsync: these rows have none. Client-subject bookings are never
    // returned — their person reference lives on the CRM Client (#6091), not here.
    // #7486 — every booking of one client of the space, whatever its state: the merge moves history too.
    Task<IReadOnlyList<BookingAggregate>> FindAllByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);
    Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingAggregate>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // Batch of CountConfirmedForSlotAsync for the feed's booked-count enrichment (#3191), keyed by slot.
    // Cross-tenant BY DESIGN, exactly like GetByClientAcrossTenantsAsync above (#2017): a student's
    // «Актуальне» spans studios, so the slots to count belong to many tenants at once. A SlotId is a
    // globally unique aggregate id (one slot lives in exactly one tenant), so a slot-only count is exact;
    // and the confirmed-booking count is the same public capacity figure already shown on the Discover
    // feed, not tenant-sensitive data. Grouping by tenant here would require threading the tenant through
    // every heterogeneous feed DTO for no isolation benefit. Slots with no confirmed booking are absent
    // from the result (the caller reads 0).
    Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken);
    // #7555 — «Активність» of the operator's studios list (D34-S1): when each of these spaces last had a booking requested. Cross-tenant by design, scoped by
    // the ids the caller passes (the page of spaces it is drawing); a space with no booking is absent from the result. Default member so the many test
    // fakes stay unchanged; the real repository answers.
    Task<IReadOnlyDictionary<TenantId, DateTimeOffset>> LastRequestedAtForTenantsAsync(IReadOnlyCollection<TenantId> tenants, CancellationToken cancellationToken)
        => throw new NotSupportedException("LastRequestedAtForTenantsAsync must be implemented by the real repository.");
    // #7370 / DEC-233 item 5 — the hall's seats of a hybrid class: confirmed bookings that attend IN PERSON only. Cross-tenant by
    // design, like CountConfirmedForSlotsAsync (a SlotId is globally unique). Default member so the many test fakes stay unchanged;
    // only a caller that reads a hybrid class asks, and the real repository answers.
    Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedInPersonForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
        => throw new NotSupportedException("CountConfirmedInPersonForSlotsAsync must be implemented by the real repository.");
    // #11449 — in the order they were asked for, oldest first, then by id: a list a person reads never comes back in the order of a random id.
    Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);

    // #7674 — for the roster's «вперше»: the slots each of these clients holds a NON-cancelled booking on, in
    // THIS tenant. Booking cannot see when a class starts, so the caller (Web) resolves the times. Clients
    // with no such booking are absent.
    Task<IReadOnlyDictionary<ClientId, IReadOnlyList<SlotId>>> GetActiveSlotIdsByClientsAsync(
        TenantId tenantId, IReadOnlyCollection<ClientId> clientIds, CancellationToken cancellationToken);
    // #9373 — spends a one-time return key atomically and returns the sealed token while it was live; null for a key that is unknown,
    // spent, expired or lost to a concurrent exchange (only one of two racing callers gets the token). Default member like the one below.
    Task<string?> ConsumeReturnKeyAsync(string keyHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("ConsumeReturnKeyAsync must be implemented by the real repository.");

    // #9046 layer 3 — a guest's booking found by the hash of its personal link token (see BookingPersonalLink). Default
    // member so the many test fakes stay unchanged; only the real repository answers.
    Task<BookingAggregate?> FindByPersonalLinkHashAsync(string tokenHash, CancellationToken cancellationToken)
        => throw new NotSupportedException("FindByPersonalLinkHashAsync must be implemented by the real repository.");
    // DEC-394 (#9279) — the invitation reads. Default members, as above, so the test fakes stay unchanged.
    // One invitation by its id, across tenants: a teacher's class may sit in a studio's hall, and the answering student has no tenant.
    Task<BookingAggregate?> FindInvitationAsync(BookingId id, CancellationToken cancellationToken)
        => throw new NotSupportedException("FindInvitationAsync must be implemented by the real repository.");

    // The seats HELD by open invitations (Requested, deadline not yet passed) per slot — added to the confirmed count wherever a class of a practitioner is filled.
    Task<IReadOnlyDictionary<SlotId, int>> CountHeldInvitationsForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int>());

    // The open invitations of a person (the student's «Потребує дії») or by a teacher (the card's «Запрошено»), newest first.
    Task<IReadOnlyList<BookingAggregate>> GetOpenInvitationsForStudentAsync(PlatformActorId studentActorId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetOpenInvitationsForStudentAsync must be implemented by the real repository.");

    Task<IReadOnlyList<BookingAggregate>> GetOpenInvitationsByTeacherAsync(PlatformActorId teacherActorId, PlatformActorId studentActorId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetOpenInvitationsByTeacherAsync must be implemented by the real repository.");

    // The sweep: open invitations whose deadline has passed.
    // D52-X69 (#12188) — a transfer proposal is read through its own two methods, never through the invitation ones above (those leave it out on purpose).
    Task<BookingAggregate?> FindTransferProposalAsync(BookingId id, CancellationToken cancellationToken)
        => throw new NotSupportedException("FindTransferProposalAsync must be implemented by the real repository.");

    // The proposal still open (Requested, deadline in the future) that would move this booking, or null.
    Task<BookingAggregate?> FindOpenTransferProposalForBookingAsync(BookingId fromBookingId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("FindOpenTransferProposalForBookingAsync must be implemented by the real repository.");

    // The proposals still open that would move any of these bookings — one read for a whole roster (the space's «Записані» shows which rows already wait for an answer).
    Task<IReadOnlyList<BookingAggregate>> GetOpenTransferProposalsForBookingsAsync(IReadOnlyCollection<BookingId> fromBookingIds, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetOpenTransferProposalsForBookingsAsync must be implemented by the real repository.");

    Task<IReadOnlyList<BookingAggregate>> GetDueInvitationsAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken)
        => throw new NotSupportedException("GetDueInvitationsAsync must be implemented by the real repository.");

    Task AddAsync(BookingAggregate booking, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);

    // #6178 — capacity is count-then-insert, and unlike the duplicate rule no index can hold it: the
    // limit is a COUNT, and the capacity lives in Scheduling. Two bookers for the last seat both read
    // N-1 and both commit. `work` runs in one transaction holding a lock keyed on the slot, so a second
    // booker for the same slot reads the count only after the first has committed or rolled back.
    // Everything that decides the seat — the count, Confirm, the save — belongs inside `work`.
    Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(SlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken);
}
