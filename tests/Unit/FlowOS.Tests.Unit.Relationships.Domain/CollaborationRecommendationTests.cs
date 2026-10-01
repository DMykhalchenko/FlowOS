using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// TRC-COLLAB-RECOMMEND-001 (#6775) — the aggregate's own rules. The rules that span several recommendations
// (dedup, cap, the permanent block) are the handler's, and are tested in CollaborationRecommendationHandlerTests.
public sealed class CollaborationRecommendationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Recommender = PlatformActorId.New();
    private static readonly PlatformActorId Practitioner = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();

    private static CollaborationRecommendation Open(
        RecommendationDirection direction = RecommendationDirection.StudioToPractitioner, string? note = "Чудова студія")
        => CollaborationRecommendation.Recommend(Recommender, direction, Practitioner, Studio, note, Now);

    [Fact]
    public void Recommend_CreatesAnOpenRecommendation_OwnedByTheRecommender_AndRaisesTheEvent()
    {
        var recommendation = Open();

        Assert.Equal(RecommendationStatus.Open, recommendation.Status);
        Assert.Equal(Recommender, recommendation.ActorId);
        Assert.Equal(Studio.Value, recommendation.StudioId);
        Assert.Equal(Now, recommendation.RecommendedAtUtc);
        Assert.Null(recommendation.ResolvedAtUtc);

        var raised = Assert.IsType<CollaborationRecommended>(Assert.Single(recommendation.DomainEvents));
        Assert.Equal(Recommender, raised.RecommenderId);
        Assert.Equal(Studio.Value, raised.StudioId);
        Assert.Equal("Чудова студія", raised.Note);
    }

    [Fact]
    public void Recommend_TrimsTheNote_AndTreatsBlankAsNone()
    {
        Assert.Equal("до справи", Open(note: "  до справи  ").Note);
        Assert.Null(Open(note: "   ").Note);
        Assert.Null(Open(note: null).Note);
    }

    [Fact]
    public void Recommend_RefusesANoteOverTheLimit_AndAcceptsOneAtIt()
    {
        Assert.Equal(CollaborationRecommendation.MaxNoteLength, Open(note: new string('я', CollaborationRecommendation.MaxNoteLength)).Note!.Length);

        var ex = Assert.Throws<InvalidOperationException>(
            () => Open(note: new string('я', CollaborationRecommendation.MaxNoteLength + 1)));
        Assert.Equal("relationships.recommendation_note_too_long", ex.Message);
    }

    [Fact]
    public void Recommend_RefusesRecommendingYourself()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CollaborationRecommendation.Recommend(
            Recommender, RecommendationDirection.PractitionerToStudio, Recommender, Studio, null, Now));
        Assert.Equal("relationships.self_recommendation_forbidden", ex.Message);
    }

    [Theory]
    [InlineData(RecommendationDirection.StudioToPractitioner, true)]
    [InlineData(RecommendationDirection.PractitionerToStudio, false)]
    public void TheRecipientIsNamedByTheDirection(RecommendationDirection direction, bool practitionerIsRecipient)
    {
        var recommendation = Open(direction);

        Assert.Equal(practitionerIsRecipient, recommendation.RecipientIsPractitioner);
        Assert.Equal(practitionerIsRecipient ? Practitioner.Value : Studio.Value, recommendation.RecipientId);
    }

    [Fact]
    public void Dismiss_ClosesAnOpenRecommendation_AndRaisesTheEvent()
    {
        var recommendation = Open();
        recommendation.ClearDomainEvents();

        recommendation.Dismiss(Now.AddHours(1));

        Assert.Equal(RecommendationStatus.Dismissed, recommendation.Status);
        Assert.Equal(Now.AddHours(1), recommendation.ResolvedAtUtc);
        Assert.IsType<CollaborationRecommendationDismissed>(Assert.Single(recommendation.DomainEvents));
    }

    [Fact]
    public void Supersede_ClosesAnOpenRecommendation_AndRaisesTheEvent()
    {
        var recommendation = Open();
        recommendation.ClearDomainEvents();

        recommendation.Supersede(Now.AddDays(1));

        Assert.Equal(RecommendationStatus.Superseded, recommendation.Status);
        Assert.IsType<CollaborationRecommendationSuperseded>(Assert.Single(recommendation.DomainEvents));
    }

    [Fact]
    public void Expire_IsRefusedBeforeTheLifetimeHasRun_AndSucceedsAtIt()
    {
        var recommendation = Open();

        var early = Assert.Throws<InvalidOperationException>(
            () => recommendation.Expire(Now + CollaborationRecommendation.OpenLifetime - TimeSpan.FromTicks(1)));
        Assert.Equal("relationships.recommendation_not_yet_expirable", early.Message);
        Assert.Equal(RecommendationStatus.Open, recommendation.Status);

        recommendation.ClearDomainEvents();
        recommendation.Expire(Now + CollaborationRecommendation.OpenLifetime);

        Assert.Equal(RecommendationStatus.Expired, recommendation.Status);
        Assert.IsType<CollaborationRecommendationExpired>(Assert.Single(recommendation.DomainEvents));
    }

    [Fact]
    public void TheLifetimeIsSevenDays()
        => Assert.Equal(TimeSpan.FromDays(7), CollaborationRecommendation.OpenLifetime);

    [Theory]
    [InlineData("dismiss")]
    [InlineData("supersede")]
    [InlineData("expire")]
    public void ARecommendationThatIsNoLongerOpenCannotBeResolvedAgain(string transition)
    {
        var recommendation = Open();
        recommendation.Dismiss(Now.AddHours(1));
        recommendation.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() =>
        {
            switch (transition)
            {
                case "dismiss": recommendation.Dismiss(Now.AddDays(8)); break;
                case "supersede": recommendation.Supersede(Now.AddDays(8)); break;
                default: recommendation.Expire(Now.AddDays(8)); break;
            }
        });

        Assert.Equal("relationships.recommendation_not_open", ex.Message);
        Assert.Equal(RecommendationStatus.Dismissed, recommendation.Status);
        Assert.Empty(recommendation.DomainEvents);
    }

    [Fact]
    public void AnonymiseRecommender_ReplacesTheRecommenderWithAFreshId_ClearsTheNote_AndKeepsTheRest()
    {
        var recommendation = Open();

        recommendation.AnonymiseRecommender();

        Assert.NotEqual(Recommender, recommendation.RecommenderId);
        Assert.NotEqual(default, recommendation.RecommenderId);
        Assert.Null(recommendation.Note);
        Assert.Equal(RecommendationStatus.Open, recommendation.Status);
        Assert.Equal(Practitioner, recommendation.PractitionerId);
        Assert.Equal(Studio.Value, recommendation.StudioId);
    }

    [Fact]
    public void AnonymiseRecommender_GivesTwoRowsDistinctIds_SoTheDedupIndexCannotCollide()
    {
        var first = Open();
        var second = Open();

        first.AnonymiseRecommender();
        second.AnonymiseRecommender();

        Assert.NotEqual(first.RecommenderId, second.RecommenderId);
    }
}
