// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class StoredPaymentMethodRepository : IStoredPaymentMethodRepository
{
    private readonly PaymentsDbContext _db;
    public StoredPaymentMethodRepository(PaymentsDbContext db) => _db = db;

    public Task<StoredPaymentMethod?> FindAsync(StoredPaymentMethodId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.StoredPaymentMethods.FirstOrDefaultAsync(m => m.Id == id && m.TenantId == tenantId, cancellationToken);

    public Task<StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken cancellationToken)
        => _db.StoredPaymentMethods.FirstOrDefaultAsync(m =>
            m.TenantId == tenantId && m.ClientId == clientId && m.Provider == provider
            && m.TokenHash == tokenHash && m.Status == StoredPaymentMethodStatus.Active,
            cancellationToken);

    public async Task<IReadOnlyList<StoredPaymentMethod>> GetByClientAsync(
        TenantId tenantId, PaymentClientId clientId, CancellationToken cancellationToken)
        => await _db.StoredPaymentMethods
            .Where(m => m.TenantId == tenantId && m.ClientId == clientId)
            .OrderByDescending(m => m.SavedAt).ThenBy(m => m.Id) // #11449
            .ToListAsync(cancellationToken);

    public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken cancellationToken)
        => _db.StoredPaymentMethods.AnyAsync(
            m => m.TenantId == tenantId && m.ClientId == clientId && m.Status == StoredPaymentMethodStatus.Active,
            cancellationToken);

    public async Task<bool> TryAddAsync(StoredPaymentMethod method, CancellationToken cancellationToken)
    {
        _db.StoredPaymentMethods.Add(method);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // uq_stored_payment_methods_active_token tripped — a concurrent webhook delivery for the
            // same (tenant, client, provider, token) committed first. Detach so the DbContext isn't
            // left tracking a half-added entity.
            _db.Entry(method).State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
