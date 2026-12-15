// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentProviderConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly PaymentsDbContext _db;
    public PaymentProviderConnectionRepository(PaymentsDbContext db) => _db = db;

    // Both halves of Owner are compared, never Id alone: a TenantId and a PlatformActorId are both
    // Guids, so matching on the value while ignoring the Kind would let one subject read the other's
    // credentials on a collision that the type system stopped expressing the moment they share a column.
    public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken)
        => _db.PaymentProviderConnections.FirstOrDefaultAsync(
            c => c.Owner.Kind == owner.Kind && c.Owner.Id == owner.Id && c.Provider == provider, cancellationToken);

    public async Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken cancellationToken)
        => await _db.PaymentProviderConnections
            .Where(c => c.Owner.Kind == owner.Kind && c.Owner.Id == owner.Id)
            .OrderBy(c => c.Provider).ToListAsync(cancellationToken);

    public Task AddAsync(PaymentProviderConnection connection, CancellationToken cancellationToken)
    {
        _db.PaymentProviderConnections.Add(connection);
        return Task.CompletedTask;
    }

    public async Task<bool> TrySaveVerificationStampAsync(CancellationToken cancellationToken)
    {
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The stamp's own outbox row was added to this context by the failed save; left tracked it would be written by the
            // next save as an event for a stamp that never landed. Drop what THIS attempt added and the stale connection itself.
            foreach (var entry in _db.ChangeTracker.Entries()
                         .Where(e => (e.State == EntityState.Added && !before.Contains(e.Entity))
                                     || (e.State == EntityState.Modified && e.Entity is PaymentProviderConnection))
                         .ToList())
                entry.State = EntityState.Detached;
            return false;
        }
    }

    // INV-PAY-009: ConnectPaymentProviderHandler reads FindAsync and then inserts, and nothing
    // serialises two first connects between them, so the loser lands on the unique index and is
    // answered with the documented key instead of a raw DbUpdateException (#8696). Only that
    // constraint is translated; any other unique violation stays a 500.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "uq_payment_provider_connections_owner_provider",
        })
        {
            throw new InvalidOperationException("payment.provider_already_connected", ex);
        }
    }
}
