// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IPaymentProviderConnectionRepository
{
    Task<PaymentProviderConnection?> FindAsync(TenantId tenantId, PaymentProvider provider, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentProviderConnection>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(PaymentProviderConnection connection, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
