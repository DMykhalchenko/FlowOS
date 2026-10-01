// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// TRC-COLLAB-RECOMMEND-001 (#6775). Every read is scoped to an actor or to a (studio, practitioner) pair — the
// platform-scoped equivalent of tenant isolation. Implemented by EfCollaborationRecommendationRepository (#6776).
public interface ICollaborationRecommendationRepository
{
    Task<CollaborationRecommendation?> FindAsync(CollaborationRecommendationId id, CancellationToken cancellationToken);

    // INV-REL-011 — true for an Open row AND a Dismissed one. A Dismissed row is the permanent per-recommender
    // block, so it is the same row as the dedup, not a second table; Expired and Superseded free the pair again.
    Task<bool> HasOpenOrDismissedAsync(
        PlatformActorId recommender, RecommendationDirection direction, Guid studioId, PlatformActorId practitioner,
        CancellationToken cancellationToken);

    // INV-REL-012 — Open recommendations from this recommender in this direction to ONE recipient
    // (the practitioner for StudioToPractitioner, the studio for PractitionerToStudio).
    Task<int> CountOpenToRecipientAsync(
        PlatformActorId recommender, RecommendationDirection direction, Guid recipientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CollaborationRecommendation>> GetForRecommenderAsync(PlatformActorId recommender, CancellationToken cancellationToken);

    // Every row the recommender wrote, in any status. Tracked — account erasure anonymises them (#6776).
    Task<IReadOnlyList<CollaborationRecommendation>> GetTrackedForRecommenderAsync(PlatformActorId recommender, CancellationToken cancellationToken);

    // Both directions: a pair that becomes a collaboration closes everything open about it. Tracked.
    Task<IReadOnlyList<CollaborationRecommendation>> GetOpenForPairAsync(
        Guid studioId, PlatformActorId practitioner, CancellationToken cancellationToken);

    // The expiry sweep: Open recommendations older than CollaborationRecommendation.OpenLifetime, oldest first,
    // bounded. Tracked — the sweep mutates them.
    Task<IReadOnlyList<CollaborationRecommendation>> GetOpenExpiredAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // The Email fallback sweep (#6777): Open recommendations made in [recommendedFromUtc, recommendedToUtc), oldest
    // first. Bounded on both sides on purpose — a fallback only ever matters shortly after its delay. Read-only.
    Task<IReadOnlyList<CollaborationRecommendation>> GetOpenRecommendedBetweenAsync(
        DateTimeOffset recommendedFromUtc, DateTimeOffset recommendedToUtc, int batchSize, CancellationToken cancellationToken);

    Task AddAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken);

    // Commits ONE recommendation's transition and answers false — instead of throwing — when another writer
    // resolved the same row first, so a row two writers race to close raises its event exactly once.
    Task<bool> TrySaveConcurrentlyAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken);

    // Raises relationships.duplicate_recommendation when the dedup index refuses the write (a lost race).
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
