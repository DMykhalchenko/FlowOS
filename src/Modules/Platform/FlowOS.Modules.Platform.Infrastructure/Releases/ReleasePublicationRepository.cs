// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Releases;
using FlowOS.Modules.Platform.Domain.Releases;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Releases;

public sealed class ReleasePublicationRepository : IReleasePublicationRepository
{
    private readonly PlatformDbContext _db;
    public ReleasePublicationRepository(PlatformDbContext db) => _db = db;

    public Task AddAsync(ReleasePublication publication, CancellationToken cancellationToken)
    {
        _db.ReleasePublications.Add(publication);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlySet<string>> GetPublishedWindowIdsAsync(CancellationToken cancellationToken)
        => (await _db.ReleasePublications
            .Select(p => p.WindowId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
