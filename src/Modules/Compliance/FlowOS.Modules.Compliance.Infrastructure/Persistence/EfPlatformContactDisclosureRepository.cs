// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Compliance.Domain.Aggregates;

namespace FlowOS.Modules.Compliance.Infrastructure.Persistence;

public sealed class EfPlatformContactDisclosureRepository : IPlatformContactDisclosureRepository
{
    private readonly ComplianceDbContext _db;

    public EfPlatformContactDisclosureRepository(ComplianceDbContext db) => _db = db;

    public async Task AddAsync(PlatformContactDisclosure disclosure, CancellationToken cancellationToken)
        => await _db.PlatformContactDisclosures.AddAsync(disclosure, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
