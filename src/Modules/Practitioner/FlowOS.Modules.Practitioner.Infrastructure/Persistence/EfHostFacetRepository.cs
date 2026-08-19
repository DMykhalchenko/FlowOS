// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.HostFacet;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfHostFacetRepository : IHostFacetRepository
{
    private readonly PractitionerDbContext _db;

    public EfHostFacetRepository(PractitionerDbContext db) => _db = db;

    public Task<HostFacetActivation?> FindAsync(HostFacetActivationId id, CancellationToken cancellationToken)
        => _db.HostFacetActivations.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task AddAsync(HostFacetActivation activation, CancellationToken cancellationToken)
    {
        _db.HostFacetActivations.Add(activation);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
