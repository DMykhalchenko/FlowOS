// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped, third-party signal: a student who follows BOTH a studio and a practitioner suggests that they
// collaborate (TRC-COLLAB-RECOMMEND-001, #6771). The student owns it — the same shape as SessionInterestRequest,
// which is why it lives here and not in Practitioner (domain review, 2026-10-01).
//
// It is a SIGNAL, never an act. It cannot create, activate or alter a StudioCollaboration, and it must never be read
// as a trust signal: Poruka and the trust ledger are endorsements a studio stakes, and nothing a student sends feeds
// them. A recipient who wants to act uses the existing invite flow, where either side can already start.
//
// The rules that span several recommendations — one open per pair (dedup), the per-recipient cap, the permanent
// per-recommender block after a Dismiss, "the recommender follows both sides", "not already collaborating" — cannot
// be held by one instance. They are enforced by the application layer and, race-proof, by a partial unique index (#6776).
public sealed class CollaborationRecommendation : IPlatformOwned, IHasDomainEvents
{
    // Free text sent to someone who has no relationship with it, copied into the outbox payload — bounded, as
    // SessionInterestRequest.MaxNoteLength is.
    public const int MaxNoteLength = 500;

    // Owner decision (#6771): an unanswered recommendation lapses after a week. Without this an Open row would hold
    // the dedup slot, and the cap, forever.
    public static readonly TimeSpan OpenLifetime = TimeSpan.FromDays(7);

    private readonly List<object> _domainEvents = [];

    public CollaborationRecommendationId Id { get; private set; }
    public PlatformActorId ActorId => RecommenderId;
    public PlatformActorId RecommenderId { get; private set; }
    public RecommendationDirection Direction { get; private set; }
    public PlatformActorId PractitionerId { get; private set; }

    // A REFERENCE, not ownership (ADR-0016's FollowedRef precedent). A Guid rather than a TenantId, because a
    // platform-owned aggregate carrying a TenantId-typed member is what PlatformScopeInvariantTests forbids.
    public Guid StudioId { get; private set; }

    public string? Note { get; private set; }
    public RecommendationStatus Status { get; private set; }
    public DateTimeOffset RecommendedAtUtc { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    public bool RecipientIsPractitioner => Direction == RecommendationDirection.StudioToPractitioner;
    public Guid RecipientId => RecipientIsPractitioner ? PractitionerId.Value : StudioId;
    public DateTimeOffset ExpiresAtUtc => RecommendedAtUtc + OpenLifetime;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private CollaborationRecommendation() { }

    private CollaborationRecommendation(
        CollaborationRecommendationId id,
        PlatformActorId recommender,
        RecommendationDirection direction,
        PlatformActorId practitioner,
        Guid studioId,
        string? note,
        DateTimeOffset now)
    {
        Id = id;
        RecommenderId = recommender;
        Direction = direction;
        PractitionerId = practitioner;
        StudioId = studioId;
        Note = note;
        Status = RecommendationStatus.Open;
        RecommendedAtUtc = now;
    }

    public static CollaborationRecommendation Recommend(
        PlatformActorId recommender,
        RecommendationDirection direction,
        PlatformActorId practitioner,
        TenantId studio,
        string? note,
        DateTimeOffset now)
    {
        if (recommender == practitioner)
            throw new InvalidOperationException("relationships.self_recommendation_forbidden");

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote?.Length > MaxNoteLength)
            throw new InvalidOperationException("relationships.recommendation_note_too_long");

        var recommendation = new CollaborationRecommendation(
            CollaborationRecommendationId.New(), recommender, direction, practitioner, studio.Value, trimmedNote, now);

        recommendation._domainEvents.Add(new CollaborationRecommended(
            recommendation.Id, recommender, direction, practitioner, recommendation.StudioId, recommendation.Note, now));
        return recommendation;
    }

    public void Dismiss(DateTimeOffset now)
    {
        Resolve(RecommendationStatus.Dismissed, now);
        _domainEvents.Add(new CollaborationRecommendationDismissed(
            Id, RecommenderId, Direction, PractitionerId, StudioId, now));
    }

    // A sweep running early must not close a recommendation the recipient can still answer.
    public void Expire(DateTimeOffset now)
    {
        EnsureOpen();
        if (now < ExpiresAtUtc)
            throw new InvalidOperationException("relationships.recommendation_not_yet_expirable");

        Resolve(RecommendationStatus.Expired, now);
        _domainEvents.Add(new CollaborationRecommendationExpired(
            Id, RecommenderId, Direction, PractitionerId, StudioId, now));
    }

    // The pair became a live collaboration — by any route, this recommendation included or not. Closing it keeps the
    // recipient from being told to consider someone they already work with.
    public void Supersede(DateTimeOffset now)
    {
        Resolve(RecommendationStatus.Superseded, now);
        _domainEvents.Add(new CollaborationRecommendationSuperseded(
            Id, RecommenderId, Direction, PractitionerId, StudioId, now));
    }

    // The recommender's account was erased (#6776). The row stays — the recipient's own history and an Open row's
    // place in the dedup index are not the recommender's to take away — but it must stop pointing at a person. A
    // FRESH id, not Guid.Empty: the dedup index is keyed on the recommender, and several anonymised rows for one
    // pair would otherwise collide on a shared placeholder. The note is free text and goes with the identity.
    public void AnonymiseRecommender()
    {
        RecommenderId = new PlatformActorId(Guid.NewGuid());
        Note = null;
    }

    private void Resolve(RecommendationStatus target, DateTimeOffset now)
    {
        EnsureOpen();
        Status = target;
        ResolvedAtUtc = now;
    }

    private void EnsureOpen()
    {
        if (Status != RecommendationStatus.Open)
            throw new InvalidOperationException("relationships.recommendation_not_open");
    }
}
