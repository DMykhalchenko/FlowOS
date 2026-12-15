// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.Modules.Booking.Domain.Entities;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class BookingRepository : IBookingRepository
{
    private const int SlotCapacityLockClass = 6178;

    private readonly BookingDbContext _db;

    public BookingRepository(BookingDbContext db) => _db = db;

    // DEC-119 — every predicate below reads TenantIdOrNull/SubjectId, the real EF-mapped columns, not
    // the backward-compatible TenantId/ClientId properties (Booking.cs): those are computed and
    // EF-ignored for in-memory reads, and a LINQ predicate needs a real, translatable column — EF
    // cannot turn a C# getter into SQL. Every method here already takes a TenantId (or is explicitly
    // cross-tenant), so filtering the nullable column against a non-null value is exactly the
    // tenant-scoped query it always was; a venue-less booking's null TenantIdOrNull never matches.
    // #9046 layer 3 — cross-tenant BY DESIGN: the caller holds a bearer token, which carries no tenant. The hash is the
    // whole key; the booking found names its own tenant for everything after.
    public Task<BookingAggregate?> FindByPersonalLinkHashAsync(string tokenHash, CancellationToken cancellationToken)
        => _db.Bookings.FirstOrDefaultAsync(b => b.PersonalLinkHash == tokenHash, cancellationToken);

    // #9373 — a return key is spent by ONE conditional UPDATE («clear, only while the hash is still this one»), so two exchanges that
    // both read the row before either wrote cannot both win: PostgreSQL re-evaluates the WHERE on the row the first one committed
    // and the loser touches 0 rows. Cross-tenant by design, like the token lookup above. ADR-0029: a transition of one aggregate's own
    // state; a row version would also make every unrelated Booking writer retry, which a one-shot key does not need.
    public async Task<string?> ConsumeReturnKeyAsync(string keyHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var seen = await _db.Bookings.AsNoTracking()
            .Where(b => b.ReturnKeyHash == keyHash)
            .Select(b => new { b.ReturnKeySealedToken, b.ReturnKeyExpiresAtUtc })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (seen is null)
            return null;

        var live = seen.ReturnKeyExpiresAtUtc is { } expires && nowUtc < expires;
        var spent = _db.Bookings.Where(b => b.ReturnKeyHash == keyHash);
        var changed = live
            ? await spent.ExecuteUpdateAsync(s => s
                .SetProperty(b => b.ReturnKeyHash, (string?)null)
                .SetProperty(b => b.ReturnKeySealedToken, (string?)null)
                .SetProperty(b => b.ReturnKeyExpiresAtUtc, (DateTimeOffset?)null)
                .SetProperty(b => b.ReturnedAtUtc, (DateTimeOffset?)nowUtc), cancellationToken).ConfigureAwait(false)
            : await spent.ExecuteUpdateAsync(s => s
                .SetProperty(b => b.ReturnKeyHash, (string?)null)
                .SetProperty(b => b.ReturnKeySealedToken, (string?)null)
                .SetProperty(b => b.ReturnKeyExpiresAtUtc, (DateTimeOffset?)null), cancellationToken).ConfigureAwait(false);
        return changed == 1 && live ? seen.ReturnKeySealedToken : null;
    }

    public Task<BookingAggregate?> FindAsync(BookingId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Bookings.FirstOrDefaultAsync(b => b.Id == id && b.TenantIdOrNull == tenantId, cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId tenantId, ClientId clientId, int skip, int take, CancellationToken cancellationToken)
        => await _db.Bookings.Where(b => b.TenantIdOrNull == tenantId && b.SubjectId == clientId.Value).OrderBy(b => b.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    // Cross-tenant by design (see IBookingRepository): the slot set is the scope.
    public async Task<IReadOnlyList<BookingAggregate>> GetBySlotIdsAsync(
        IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return [];

        var ids = slotIds.Distinct().ToList();
        return await _db.Bookings
            .Where(b => ids.Contains(b.SlotId))
            .OrderByDescending(b => b.RequestedAtUtc)
            .ThenByDescending(b => b.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BookingAggregate>> GetConfirmedWalkInsConfirmedBetweenAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.Source == BookingSource.WalkIn && b.Status == BookingStatus.Confirmed && b.ConfirmedAtUtc >= fromUtc && b.ConfirmedAtUtc <= toUtc)
            .OrderBy(b => b.ConfirmedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<BookingAggregate>> GetByIdsAsync(IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return [];

        var wanted = ids.Distinct().ToList();
        return await _db.Bookings.Where(b => wanted.Contains(b.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<int> CountByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => _db.Bookings.CountAsync(b => b.TenantIdOrNull == tenantId && b.SubjectId == clientId.Value, cancellationToken);

    // No tenant filter here — the only method on this interface without one — so, unlike its siblings,
    // this one must name the subject KIND explicitly rather than lean on a non-null tenant to imply it:
    // nothing else here rules out a coincidental collision between a ClientId and a PlatformActorId.
    public async Task<IReadOnlyList<BookingAggregate>> GetByClientAcrossTenantsAsync(ClientId clientId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.Client && b.SubjectId == clientId.Value)
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingAttributionRow>> GetAttributionRowsAsync(TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => await _db.Bookings.AsNoTracking()
            // #11965 — a moved booking is the same arrival as the one it replaced, not a new one.
            .Where(b => b.RequestedAtUtc >= fromUtc && b.RequestedAtUtc < toUtc && (tenant == null || b.TenantIdOrNull == tenant) && b.RescheduledFromBookingId == null)
            .Select(b => new BookingAttributionRow(b.RequestedAtUtc, b.Attribution))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return [];

        return await _db.Bookings.AsNoTracking()
            .Where(b => b.RequestedAtUtc >= fromUtc && b.RequestedAtUtc < toUtc && slotIds.Contains(b.SlotId) && b.RescheduledFromBookingId == null)
            .Select(b => new BookingAttributionRow(b.RequestedAtUtc, b.Attribution))
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountConfirmedByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => _db.Bookings.CountAsync(
            b => b.TenantIdOrNull == tenantId
              && b.SubjectId == clientId.Value
              && b.Status == Domain.Entities.BookingStatus.Confirmed,
            cancellationToken);

    public async Task<IReadOnlyList<SlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantIdOrNull == tenantId
                     && b.SubjectId == clientId.Value
                     && b.Status == Domain.Entities.BookingStatus.Confirmed)
            .Select(b => b.SlotId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.AnyAsync(
            b => b.TenantIdOrNull == tenantId
              && b.SubjectId == clientId.Value
              && b.SlotId == slotId
              && b.Status != Domain.Entities.BookingStatus.Cancelled,
            cancellationToken);

    public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, Domain.ValueObjects.BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.AnyAsync(
            b => b.TenantIdOrNull == tenantId
              && b.SubjectKind == subject.Kind
              && b.SubjectId == subject.Id
              && b.SlotId == slotId
              && b.Status != Domain.Entities.BookingStatus.Cancelled,
            cancellationToken);

    public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.CountAsync(
            b => b.TenantIdOrNull == tenantId
              && b.SlotId == slotId
              && b.Status == Domain.Entities.BookingStatus.Confirmed,
            cancellationToken);

    // #5159 — no tenant filter, same reasoning as GetByClientAcrossTenantsAsync above: a venue-less
    // booking has none, so SubjectKind is what narrows the match instead.
    public Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.AnyAsync(
            b => b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.PlatformActor
              && b.SubjectId == actorId.Value
              && b.SlotId == slotId
              && b.Status != Domain.Entities.BookingStatus.Cancelled,
            cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> FindAllByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantIdOrNull == tenantId && b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.Client && b.SubjectId == clientId.Value)
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.AnyAsync(
            b => b.TenantIdOrNull == tenantId
              && b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.Client
              && b.SubjectId == clientId.Value
              && b.SlotId == slotId
              && b.Status != Domain.Entities.BookingStatus.Cancelled,
            cancellationToken);

    // #6092, DEC-137 §4 — same no-tenant-filter reasoning as HasActiveBookingForSlotByActorAsync above.
    public async Task<IReadOnlyList<BookingAggregate>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.PlatformActor && b.SubjectId == actorId.Value)
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public Task<BookingAggregate?> FindInvitationAsync(BookingId id, CancellationToken cancellationToken)
        => _db.Bookings.FirstOrDefaultAsync(b => b.Id == id && b.InvitedByActorId != null && b.TransferFromBookingId == null, cancellationToken);

    public async Task<IReadOnlyDictionary<SlotId, int>> CountHeldInvitationsForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return new Dictionary<SlotId, int>();

        var wanted = slotIds.Distinct().ToList();
        var rows = await _db.Bookings
            .Where(b => wanted.Contains(b.SlotId) && b.InvitedByActorId != null && b.Status == Domain.Entities.BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc)
            .GroupBy(b => b.SlotId)
            .Select(g => new { SlotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(r => r.SlotId, r => r.Count);
    }

    public async Task<IReadOnlyList<BookingAggregate>> GetOpenInvitationsForStudentAsync(PlatformActorId studentActorId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.PlatformActor && b.SubjectId == studentActorId.Value
                && b.InvitedByActorId != null && b.TransferFromBookingId == null && b.Status == Domain.Entities.BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc)
            .OrderByDescending(b => b.RequestedAtUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<BookingAggregate>> GetOpenInvitationsByTeacherAsync(PlatformActorId teacherActorId, PlatformActorId studentActorId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.PlatformActor && b.SubjectId == studentActorId.Value
                && b.InvitedByActorId == teacherActorId.Value && b.TransferFromBookingId == null && b.Status == Domain.Entities.BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc)
            .OrderByDescending(b => b.RequestedAtUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<BookingAggregate?> FindTransferProposalAsync(BookingId id, CancellationToken cancellationToken)
        => _db.Bookings.FirstOrDefaultAsync(b => b.Id == id && b.TransferFromBookingId != null, cancellationToken);

    public Task<BookingAggregate?> FindOpenTransferProposalForBookingAsync(BookingId fromBookingId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => _db.Bookings.FirstOrDefaultAsync(
            b => b.TransferFromBookingId == fromBookingId.Value && b.Status == Domain.Entities.BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc, cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> GetOpenTransferProposalsForBookingsAsync(IReadOnlyCollection<BookingId> fromBookingIds, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        if (fromBookingIds.Count == 0)
            return [];

        var from = fromBookingIds.Select(id => id.Value).ToList();
        return await _db.Bookings
            .Where(b => b.TransferFromBookingId != null && from.Contains(b.TransferFromBookingId.Value) && b.Status == Domain.Entities.BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc)
            .OrderBy(b => b.RequestedAtUtc).ThenBy(b => b.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BookingAggregate>> GetDueInvitationsAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.InvitedByActorId != null && b.Status == Domain.Entities.BookingStatus.Requested && b.InviteExpiresAtUtc <= nowUtc)
            .OrderBy(b => b.InviteExpiresAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedForSlotsAsync(
        IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return new Dictionary<SlotId, int>();

        // ids.Contains(b.SlotId) over a value-object id list translates to SQL IN — the same pattern
        // ClientRepository/ScheduleSlotRepository use. Cross-tenant by design (see IBookingRepository).
        var ids = slotIds.Distinct().ToList();
        var counts = await _db.Bookings
            .Where(b => ids.Contains(b.SlotId) && b.Status == Domain.Entities.BookingStatus.Confirmed)
            .GroupBy(b => b.SlotId)
            .Select(g => new { SlotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return counts.ToDictionary(x => x.SlotId, x => x.Count);
    }

    public async Task<IReadOnlyDictionary<TenantId, DateTimeOffset>> LastRequestedAtForTenantsAsync(
        IReadOnlyCollection<TenantId> tenants, CancellationToken cancellationToken)
    {
        if (tenants.Count == 0)
            return new Dictionary<TenantId, DateTimeOffset>();

        // shortcut: one MAX per space of the page (at most 50), because a TenantId list against the value-converted nullable column does not translate (it throws
        // against PostgreSQL, found by BookingLastRequestedAtTests) — upgrade when a caller asks for hundreds at once.
        var last = new Dictionary<TenantId, DateTimeOffset>();
        foreach (var tenant in tenants.Distinct())
        {
            var at = await _db.Bookings
                .Where(b => b.TenantIdOrNull == tenant)
                .MaxAsync(b => (DateTimeOffset?)b.RequestedAtUtc, cancellationToken)
                .ConfigureAwait(false);
            if (at is { } found)
                last[tenant] = found;
        }

        return last;
    }

    public async Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedInPersonForSlotsAsync(
        IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return new Dictionary<SlotId, int>();

        var ids = slotIds.Distinct().ToList();
        var counts = await _db.Bookings
            .Where(b => ids.Contains(b.SlotId)
                     && b.Status == Domain.Entities.BookingStatus.Confirmed
                     && b.AttendanceMode == Domain.ValueObjects.AttendanceMode.InPerson)
            .GroupBy(b => b.SlotId)
            .Select(g => new { SlotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return counts.ToDictionary(x => x.SlotId, x => x.Count);
    }

    public async Task<IReadOnlyList<BookingAggregate>> GetByMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantIdOrNull == tenantId && b.MembershipId == membershipId)
            .OrderBy(b => b.RequestedAtUtc)
            .ThenBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantIdOrNull == tenantId && b.SlotId == slotId)
            .OrderBy(b => b.RequestedAtUtc)
            .ThenBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<ClientId, IReadOnlyList<SlotId>>> GetActiveSlotIdsByClientsAsync(
        TenantId tenantId, IReadOnlyCollection<ClientId> clientIds, CancellationToken cancellationToken)
    {
        if (clientIds.Count == 0)
            return new Dictionary<ClientId, IReadOnlyList<SlotId>>();

        var ids = clientIds.Select(c => c.Value).Distinct().ToList();
        var rows = await _db.Bookings
            .Where(b => b.TenantIdOrNull == tenantId
                     && b.SubjectKind == Domain.ValueObjects.BookingSubjectKind.Client
                     && ids.Contains(b.SubjectId)
                     && b.Status != Domain.Entities.BookingStatus.Cancelled)
            .Select(b => new { b.SubjectId, b.SlotId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .GroupBy(r => r.SubjectId)
            .ToDictionary(g => new ClientId(g.Key), g => (IReadOnlyList<SlotId>)g.Select(r => r.SlotId).Distinct().ToList());
    }

    public Task AddAsync(BookingAggregate booking, CancellationToken cancellationToken)
    {
        _db.Bookings.Add(booking);
        return Task.CompletedTask;
    }

    // #3291 — the unique index ux_bookings_active_client_slot is the SECOND half of the duplicate rule;
    // Booking.Confirm's check is the first, and it is check-then-act, so the loser of a race reaches the
    // database and is rejected there. Translate that rejection into the SAME domain error the guard
    // raises, so both paths answer identically instead of one returning a localized message and the other
    // an unhandled DbUpdateException. The EF/Npgsql types stay here, in infrastructure, by design: the
    // application layer must not learn what a 23505 is.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsActiveBookingUniquenessViolation(ex))
        {
            throw new InvalidOperationException("booking.duplicate_active_booking", ex);
        }
    }

    // A transaction-scoped advisory lock rather than SELECT … FOR UPDATE: there is no row to lock — the
    // slot lives in Scheduling's tables, and the bookings that would be counted may not exist yet. The
    // two-key form with a fixed class id keeps this lock out of any other advisory-lock user's key space;
    // a hashtext collision between two slots only serialises them, it never admits an extra booking.
    public async Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(
        SlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
    {
        // An ambient transaction is joined rather than nested (Npgsql has none); the lock taken inside it
        // lasts until that transaction ends, which is what the caller who opened it is relying on.
        if (_db.Database.CurrentTransaction is not null)
        {
            await AcquireSlotCapacityLockAsync(slotId, cancellationToken).ConfigureAwait(false);
            return await work(cancellationToken).ConfigureAwait(false);
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await AcquireSlotCapacityLockAsync(slotId, cancellationToken).ConfigureAwait(false);
        var result = await work(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    private Task AcquireSlotCapacityLockAsync(SlotId slotId, CancellationToken cancellationToken)
        => _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({SlotCapacityLockClass}, hashtext({slotId.Value.ToString()}))",
            cancellationToken);

    // Matched on the index NAME, not on the bare SQLSTATE: 23505 covers every unique violation on this
    // table, and translating an unrelated one into "you already booked this" would be a confident lie.
    // DEC-119 added a second index for the venue-less case (Postgres treats distinct NULLs as
    // non-colliding, so the tenant-scoped index alone would never catch a duplicate venue-less
    // booking) — both names mean the same domain error.
    private static bool IsActiveBookingUniquenessViolation(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" } pg
           && (pg.ConstraintName == "ux_bookings_active_client_slot" || pg.ConstraintName == "ux_bookings_active_actor_slot");
}
