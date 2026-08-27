// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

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

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
