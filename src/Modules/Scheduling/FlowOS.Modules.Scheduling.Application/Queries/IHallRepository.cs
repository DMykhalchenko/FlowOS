// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IHallRepository
{
    Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(Hall hall, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task DeleteAsync(Hall hall, CancellationToken cancellationToken);
}
