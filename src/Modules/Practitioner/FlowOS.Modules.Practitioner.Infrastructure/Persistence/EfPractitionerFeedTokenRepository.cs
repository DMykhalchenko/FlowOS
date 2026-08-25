// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Feeds;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

public sealed class EfPractitionerFeedTokenRepository : IPractitionerFeedTokenRepository
{
    private readonly PractitionerDbContext _db;

    public EfPractitionerFeedTokenRepository(PractitionerDbContext db) => _db = db;

    public Task<PractitionerFeedToken?> FindAsync(PlatformActorId actorId, FeedKind kind, CancellationToken cancellationToken)
        => _db.PractitionerFeedTokens
              .FirstOrDefaultAsync(t => t.ActorId == actorId && t.Kind == kind, cancellationToken);

    public Task<PractitionerFeedToken?> FindByValueAsync(FeedTokenValue tokenValue, CancellationToken cancellationToken)
        => _db.PractitionerFeedTokens
              .FirstOrDefaultAsync(t => t.TokenValue == tokenValue, cancellationToken);

    public Task AddAsync(PractitionerFeedToken token, CancellationToken cancellationToken)
    {
        _db.PractitionerFeedTokens.Add(token);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
