using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeCollaborationRecommendationRepository : ICollaborationRecommendationRepository
{
    private readonly List<CollaborationRecommendation> _rows = [];

    public IReadOnlyList<CollaborationRecommendation> Rows => _rows;
    public int SaveChangesCallCount { get; private set; }

    // Set by a test to simulate another writer having resolved the row first.
    public HashSet<CollaborationRecommendationId> LoseTheRaceFor { get; } = [];

    public void Seed(CollaborationRecommendation row) => _rows.Add(row);

    public Task<CollaborationRecommendation?> FindAsync(CollaborationRecommendationId id, CancellationToken cancellationToken)
        => Task.FromResult(_rows.FirstOrDefault(r => r.Id == id));

    public Task<bool> HasOpenOrDismissedAsync(
        PlatformActorId recommender, RecommendationDirection direction, Guid studioId, PlatformActorId practitioner,
        CancellationToken cancellationToken)
        => Task.FromResult(_rows.Any(r =>
            r.RecommenderId == recommender && r.Direction == direction && r.StudioId == studioId && r.PractitionerId == practitioner
            && r.Status is RecommendationStatus.Open or RecommendationStatus.Dismissed));

    public Task<int> CountOpenToRecipientAsync(
        PlatformActorId recommender, RecommendationDirection direction, Guid recipientId, CancellationToken cancellationToken)
        => Task.FromResult(_rows.Count(r =>
            r.RecommenderId == recommender && r.Direction == direction && r.RecipientId == recipientId
            && r.Status == RecommendationStatus.Open));

    public Task<IReadOnlyList<CollaborationRecommendation>> GetForRecommenderAsync(PlatformActorId recommender, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CollaborationRecommendation>>([.. _rows.Where(r => r.RecommenderId == recommender)]);

    public Task<IReadOnlyList<CollaborationRecommendation>> GetTrackedForRecommenderAsync(PlatformActorId recommender, CancellationToken cancellationToken)
        => GetForRecommenderAsync(recommender, cancellationToken);

    public Task<IReadOnlyList<CollaborationRecommendation>> GetOpenForPairAsync(
        Guid studioId, PlatformActorId practitioner, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CollaborationRecommendation>>(
            [.. _rows.Where(r => r.StudioId == studioId && r.PractitionerId == practitioner && r.Status == RecommendationStatus.Open)]);

    public Task<IReadOnlyList<CollaborationRecommendation>> GetOpenExpiredAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CollaborationRecommendation>>(
            [.. _rows.Where(r => r.Status == RecommendationStatus.Open && r.ExpiresAtUtc <= now).OrderBy(r => r.RecommendedAtUtc).Take(batchSize)]);

    public Task<IReadOnlyList<CollaborationRecommendation>> GetOpenRecommendedBetweenAsync(
        DateTimeOffset recommendedFromUtc, DateTimeOffset recommendedToUtc, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CollaborationRecommendation>>([.. _rows
            .Where(r => r.Status == RecommendationStatus.Open && r.RecommendedAtUtc >= recommendedFromUtc && r.RecommendedAtUtc < recommendedToUtc)
            .OrderBy(r => r.RecommendedAtUtc)
            .Take(batchSize)]);

    public Task AddAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken)
    {
        _rows.Add(recommendation);
        return Task.CompletedTask;
    }

    public Task<bool> TrySaveConcurrentlyAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.FromResult(!LoseTheRaceFor.Contains(recommendation.Id));
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
