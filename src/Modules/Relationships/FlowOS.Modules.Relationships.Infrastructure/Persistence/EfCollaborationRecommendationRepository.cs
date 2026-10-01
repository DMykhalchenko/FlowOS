// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfCollaborationRecommendationRepository : ICollaborationRecommendationRepository
{
    private const string UniqueViolation = "23505";

    private readonly RelationshipsDbContext _db;

    public EfCollaborationRecommendationRepository(RelationshipsDbContext db) => _db = db;

    public Task<CollaborationRecommendation?> FindAsync(CollaborationRecommendationId id, CancellationToken cancellationToken)
        => _db.CollaborationRecommendations.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> HasOpenOrDismissedAsync(
        PlatformActorId recommender, RecommendationDirection direction, Guid studioId, PlatformActorId practitioner,
        CancellationToken cancellationToken)
        => _db.CollaborationRecommendations.AnyAsync(
            r => r.RecommenderId == recommender && r.Direction == direction && r.StudioId == studioId
                && r.PractitionerId == practitioner
                && (r.Status == RecommendationStatus.Open || r.Status == RecommendationStatus.Dismissed),
            cancellationToken);

    // The recipient is a practitioner for one direction and a studio for the other, so the column to compare is
    // chosen by the direction — a recipient id that happens to equal a studio's must not count a practitioner's rows.
    public Task<int> CountOpenToRecipientAsync(
        PlatformActorId recommender, RecommendationDirection direction, Guid recipientId, CancellationToken cancellationToken)
        => direction == RecommendationDirection.StudioToPractitioner
            ? _db.CollaborationRecommendations.CountAsync(
                r => r.RecommenderId == recommender && r.Direction == direction
                    && r.PractitionerId == new PlatformActorId(recipientId) && r.Status == RecommendationStatus.Open,
                cancellationToken)
            : _db.CollaborationRecommendations.CountAsync(
                r => r.RecommenderId == recommender && r.Direction == direction
                    && r.StudioId == recipientId && r.Status == RecommendationStatus.Open,
                cancellationToken);

    public async Task<IReadOnlyList<CollaborationRecommendation>> GetForRecommenderAsync(PlatformActorId recommender, CancellationToken cancellationToken)
        => await _db.CollaborationRecommendations.AsNoTracking()
            .Where(r => r.RecommenderId == recommender)
            .OrderByDescending(r => r.RecommendedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CollaborationRecommendation>> GetTrackedForRecommenderAsync(PlatformActorId recommender, CancellationToken cancellationToken)
        => await _db.CollaborationRecommendations
            .Where(r => r.RecommenderId == recommender)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CollaborationRecommendation>> GetOpenForPairAsync(
        Guid studioId, PlatformActorId practitioner, CancellationToken cancellationToken)
        => await _db.CollaborationRecommendations
            .Where(r => r.StudioId == studioId && r.PractitionerId == practitioner && r.Status == RecommendationStatus.Open)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // RecommendedAtUtc + OpenLifetime is a computed member EF cannot translate, so the cutoff is computed here and
    // compared against the stored column. Oldest first, so a backlog drains in the order it lapsed.
    public async Task<IReadOnlyList<CollaborationRecommendation>> GetOpenExpiredAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var cutoff = now - CollaborationRecommendation.OpenLifetime;
        return await _db.CollaborationRecommendations
            .Where(r => r.Status == RecommendationStatus.Open && r.RecommendedAtUtc <= cutoff)
            .OrderBy(r => r.RecommendedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CollaborationRecommendation>> GetOpenRecommendedBetweenAsync(
        DateTimeOffset recommendedFromUtc, DateTimeOffset recommendedToUtc, int batchSize, CancellationToken cancellationToken)
        => await _db.CollaborationRecommendations.AsNoTracking()
            .Where(r => r.Status == RecommendationStatus.Open
                && r.RecommendedAtUtc >= recommendedFromUtc && r.RecommendedAtUtc < recommendedToUtc)
            .OrderBy(r => r.RecommendedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken)
    {
        _db.CollaborationRecommendations.Add(recommendation);
        return Task.CompletedTask;
    }

    public async Task<bool> TrySaveConcurrentlyAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken)
    {
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Drop only what THIS attempt added (the recommendation's own outbox rows) and detach the row, so
            // whatever commits on this scope next is not poisoned by a Modified row that lost its race.
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            _db.Entry(recommendation).State = EntityState.Detached;
            return false;
        }
    }

    // INV-REL-011's second half: the handler's check is check-then-act, so the loser of a race reaches the index.
    // Translate THAT index's refusal — matched by name, never by the bare SQLSTATE — into the error the check raises.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == CollaborationRecommendationConfiguration.OpenOrDismissedUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.Relationships.DuplicateRecommendation, ex);
        }
    }
}
