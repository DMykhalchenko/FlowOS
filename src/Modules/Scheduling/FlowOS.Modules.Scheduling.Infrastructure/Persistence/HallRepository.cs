// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class HallRepository : IHallRepository
{
    private readonly SchedulingDbContext _db;

    public HallRepository(SchedulingDbContext db) => _db = db;

    public Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Halls
            .FirstOrDefaultAsync(h => h.Id == id && h.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.Halls.Where(h => h.TenantId == tenantId).OrderBy(h => h.Name).ThenBy(h => h.Id).ToListAsync(cancellationToken);

    public Task AddAsync(Hall hall, CancellationToken cancellationToken)
    {
        _db.Halls.Add(hall);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Hall hall, CancellationToken cancellationToken)
    {
        _db.Halls.Remove(hall);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
