// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentProviderConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly PaymentsDbContext _db;
    public PaymentProviderConnectionRepository(PaymentsDbContext db) => _db = db;

    public Task<PaymentProviderConnection?> FindAsync(TenantId tenantId, PaymentProvider provider, CancellationToken cancellationToken)
        => _db.PaymentProviderConnections.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Provider == provider, cancellationToken);

    public async Task<IReadOnlyList<PaymentProviderConnection>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.PaymentProviderConnections.Where(c => c.TenantId == tenantId).OrderBy(c => c.Provider).ToListAsync(cancellationToken);

    public Task AddAsync(PaymentProviderConnection connection, CancellationToken cancellationToken)
    {
        _db.PaymentProviderConnections.Add(connection);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
