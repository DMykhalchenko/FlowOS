using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// TRC-COLLAB-RECOMMEND-001 (#6775) — the rules that span several recommendations or another aggregate:
// INV-REL-011 (follow both, dedup, the permanent per-recommender block) and INV-REL-012 (the cap).
public sealed class CollaborationRecommendationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeCollaborationRecommendationRepository _recommendations = new();
    private readonly FakeEdgeRepository _edges = new();
    private readonly FakeCollaborationProbe _collaborations = new();
    private readonly FakeHostProbe _hosts = new();
    private readonly PlatformActorId _recommender = PlatformActorId.New();
    private readonly PlatformActorId _practitioner = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();

    private RecommendCollaborationHandler RecommendHandler() => new(_recommendations, _edges, _collaborations, new FixedClock(Now));

    private async Task FollowBothAsync(PlatformActorId? recommender = null)
    {
        var who = recommender ?? _recommender;
        await _edges.AddFollowAsync(FollowEdge.Open(who, FollowedRef.ForStudio(_studio)), default);
        await _edges.AddFollowAsync(FollowEdge.Open(who, FollowedRef.ForActor(_practitioner)), default);
    }

    private Task<CollaborationRecommendationId> RecommendAsync(
        RecommendationDirection direction = RecommendationDirection.StudioToPractitioner,
        PlatformActorId? recommender = null,
        PlatformActorId? practitioner = null,
        TenantId? studio = null)
        => RecommendHandler().HandleAsync(
            new RecommendCollaborationCommand(
                recommender ?? _recommender, direction, practitioner ?? _practitioner, studio ?? _studio, "Варто спробувати"),
            default);

    private async Task AssertRefusedAsync(string code, Func<Task> act)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal(code, ex.Message);
    }

    [Theory]
    [InlineData(RecommendationDirection.StudioToPractitioner)]
    [InlineData(RecommendationDirection.PractitionerToStudio)]
    public async Task Recommend_ByAnActorWhoFollowsBothSides_CreatesAnOpenRecommendation_InEitherDirection(RecommendationDirection direction)
    {
        await FollowBothAsync();

        var id = await RecommendAsync(direction);

        var row = Assert.Single(_recommendations.Rows);
        Assert.Equal(id, row.Id);
        Assert.Equal(RecommendationStatus.Open, row.Status);
        Assert.Equal(direction, row.Direction);
        Assert.Equal(Now, row.RecommendedAtUtc);
        Assert.Equal(1, _recommendations.SaveChangesCallCount);
    }

    [Fact]
    public async Task Recommend_WithoutFollowingTheStudio_IsRefusedAsUnavailable()
    {
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForActor(_practitioner)), default);

        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationUnavailable, () => RecommendAsync());
        Assert.Empty(_recommendations.Rows);
    }

    [Fact]
    public async Task Recommend_WithoutFollowingThePractitioner_IsRefusedAsUnavailable()
    {
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForStudio(_studio)), default);

        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationUnavailable, () => RecommendAsync());
        Assert.Empty(_recommendations.Rows);
    }

    // Following a DIFFERENT studio does not entitle the recommender to name this one: the relationship is checked
    // against the target, never taken from the payload.
    [Fact]
    public async Task Recommend_ForAStudioTheRecommenderDoesNotFollow_IsRefusedEvenIfTheyFollowAnother()
    {
        await FollowBothAsync();

        await AssertRefusedAsync(
            DomainErrorCodes.Relationships.RecommendationUnavailable, () => RecommendAsync(studio: TenantId.New()));
        Assert.Empty(_recommendations.Rows);
    }

    // The block must not be revealed, so it answers exactly as "no relationship / no such target" does.
    [Fact]
    public async Task Recommend_ByAnActorThePractitionerBlocked_IsRefusedWithTheSameCodeAsNoRelationship()
    {
        await FollowBothAsync();
        await _edges.AddFollowBlockAsync(FollowBlock.Open(_practitioner, _recommender), default);

        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationUnavailable, () => RecommendAsync());
        Assert.Empty(_recommendations.Rows);
    }

    [Fact]
    public async Task Recommend_IsNotRefused_ByABlockInTheOtherDirection()
    {
        await FollowBothAsync();
        await _edges.AddFollowBlockAsync(FollowBlock.Open(_recommender, _practitioner), default);

        await RecommendAsync();

        Assert.Single(_recommendations.Rows);
    }

    [Fact]
    public async Task Recommend_ForAPairThatAlreadyCollaborates_IsRefused()
    {
        await FollowBothAsync();
        _collaborations.Live[(_studio, _practitioner)] = StudioCollaborationLiveness.Established;

        await AssertRefusedAsync(DomainErrorCodes.Relationships.AlreadyCollaborating, () => RecommendAsync());
        Assert.Empty(_recommendations.Rows);
    }

    // A pending invitation is not public, so it must not be told apart from "no relationship" (review of #6785).
    [Fact]
    public async Task Recommend_ForAPairWithAPendingInvitation_AnswersExactlyAsNoRelationshipDoes()
    {
        await FollowBothAsync();
        _collaborations.Live[(_studio, _practitioner)] = StudioCollaborationLiveness.Invited;

        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationUnavailable, () => RecommendAsync());
        Assert.Empty(_recommendations.Rows);
    }

    [Fact]
    public async Task Recommend_TheSamePairAndDirectionTwice_IsRefusedAsDuplicate()
    {
        await FollowBothAsync();
        await RecommendAsync();

        await AssertRefusedAsync(DomainErrorCodes.Relationships.DuplicateRecommendation, () => RecommendAsync());
        Assert.Single(_recommendations.Rows);
    }

    [Fact]
    public async Task Recommend_TheSamePairInTheOtherDirection_IsNotADuplicate()
    {
        await FollowBothAsync();
        await RecommendAsync(RecommendationDirection.StudioToPractitioner);

        await RecommendAsync(RecommendationDirection.PractitionerToStudio);

        Assert.Equal(2, _recommendations.Rows.Count);
    }

    // The permanent block: a Dismissed row stops the SAME recommender for good, and answers with the duplicate code
    // so the dismissal is not disclosed.
    [Fact]
    public async Task Recommend_AfterTheRecipientDismissed_IsBlockedForThatRecommender_WithTheDuplicateCode()
    {
        await FollowBothAsync();
        var id = await RecommendAsync();
        _recommendations.Rows.Single(r => r.Id == id).Dismiss(Now.AddHours(1));

        await AssertRefusedAsync(DomainErrorCodes.Relationships.DuplicateRecommendation, () => RecommendAsync());
    }

    [Fact]
    public async Task Recommend_AfterADismissal_IsStillOpenToADifferentRecommender()
    {
        await FollowBothAsync();
        var id = await RecommendAsync();
        _recommendations.Rows.Single(r => r.Id == id).Dismiss(Now.AddHours(1));
        var other = PlatformActorId.New();
        await FollowBothAsync(other);

        await RecommendAsync(recommender: other);

        Assert.Equal(2, _recommendations.Rows.Count);
    }

    [Theory]
    [InlineData(RecommendationStatus.Expired)]
    [InlineData(RecommendationStatus.Superseded)]
    public async Task Recommend_AfterTheEarlierOneExpiredOrWasSuperseded_IsAllowedAgain(RecommendationStatus resolved)
    {
        await FollowBothAsync();
        var id = await RecommendAsync();
        var row = _recommendations.Rows.Single(r => r.Id == id);
        if (resolved == RecommendationStatus.Expired) row.Expire(Now + CollaborationRecommendation.OpenLifetime);
        else row.Supersede(Now.AddDays(1));

        await RecommendAsync();

        Assert.Equal(2, _recommendations.Rows.Count);
    }

    [Fact]
    public async Task Recommend_BeyondTheCapForOneRecipient_IsRefused_AndAResolvedOneFreesAPlace()
    {
        var studios = Enumerable.Range(0, RecommendCollaborationHandler.MaxOpenRecommendationsPerRecipient + 1)
            .Select(_ => TenantId.New()).ToList();
        foreach (var studio in studios)
            await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForStudio(studio)), default);
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForActor(_practitioner)), default);

        // StudioToPractitioner: the recipient is the practitioner, so three studios fill the cap.
        foreach (var studio in studios.Take(RecommendCollaborationHandler.MaxOpenRecommendationsPerRecipient))
            await RecommendAsync(studio: studio);

        await AssertRefusedAsync(
            DomainErrorCodes.Relationships.TooManyOpenRecommendations, () => RecommendAsync(studio: studios[^1]));

        _recommendations.Rows[0].Supersede(Now.AddDays(1));
        await RecommendAsync(studio: studios[^1]);
    }

    [Fact]
    public async Task TheCap_IsPerRecipient_NotPerRecommender()
    {
        var otherPractitioner = PlatformActorId.New();
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForStudio(_studio)), default);
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForActor(_practitioner)), default);
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForActor(otherPractitioner)), default);
        await RecommendAsync();

        await RecommendAsync(practitioner: otherPractitioner);

        Assert.Equal(2, _recommendations.Rows.Count);
    }

    [Fact]
    public async Task Dismiss_ByThePractitioner_ForAStudioToPractitionerRecommendation_Closes_AndBlocksRepeats()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.StudioToPractitioner);

        await DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(id, _practitioner), default);

        Assert.Equal(RecommendationStatus.Dismissed, _recommendations.Rows.Single().Status);
        await AssertRefusedAsync(DomainErrorCodes.Relationships.DuplicateRecommendation, () => RecommendAsync());
    }

    [Fact]
    public async Task Dismiss_ByAnyHostOfTheStudio_ForAPractitionerToStudioRecommendation_Closes()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.PractitionerToStudio);
        var host = PlatformActorId.New();
        _hosts.Hosts.Add((host, _studio));

        await DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(id, host), default);

        Assert.Equal(RecommendationStatus.Dismissed, _recommendations.Rows.Single().Status);
    }

    [Fact]
    public async Task Dismiss_ByTheRecommender_ByAStrangerOrAHostOfAnotherStudio_IsRefusedAsNotFound()
    {
        await FollowBothAsync();
        var toPractitioner = await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        var toStudio = await RecommendAsync(RecommendationDirection.PractitionerToStudio);
        var hostOfAnotherStudio = PlatformActorId.New();
        _hosts.Hosts.Add((hostOfAnotherStudio, TenantId.New()));

        // The recommender is not the recipient of their own recommendation.
        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationNotFound,
            () => DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(toPractitioner, _recommender), default));
        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationNotFound,
            () => DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(toStudio, _recommender), default));
        // A practitioner is no recipient of a recommendation addressed to the studio, and a host of another studio
        // is no recipient of this one.
        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationNotFound,
            () => DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(toStudio, _practitioner), default));
        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationNotFound,
            () => DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(toStudio, hostOfAnotherStudio), default));

        Assert.All(_recommendations.Rows, r => Assert.Equal(RecommendationStatus.Open, r.Status));
    }

    [Fact]
    public async Task Dismiss_OfAnUnknownId_AnswersWithTheSameCodeAsNotAddressedToYou()
        => await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationNotFound,
            () => DismissHandler().HandleAsync(
                new DismissCollaborationRecommendationCommand(CollaborationRecommendationId.New(), _practitioner), default));

    [Fact]
    public async Task Dismiss_Twice_IsRefusedAsNotOpen()
    {
        await FollowBothAsync();
        var id = await RecommendAsync();
        var command = new DismissCollaborationRecommendationCommand(id, _practitioner);
        await DismissHandler().HandleAsync(command, default);

        await AssertRefusedAsync(DomainErrorCodes.Relationships.RecommendationNotOpen, () => DismissHandler().HandleAsync(command, default));
    }

    [Fact]
    public async Task ExpireSweep_ClosesOnlyRecommendationsPastTheirLifetime_AndLeavesARaceLoserAsItIs()
    {
        await FollowBothAsync();
        var old = await RecommendAsync();
        var raced = await RecommendAsync(RecommendationDirection.PractitionerToStudio);
        var later = Now + CollaborationRecommendation.OpenLifetime;
        _recommendations.Seed(CollaborationRecommendation.Recommend(
            _recommender, RecommendationDirection.StudioToPractitioner, PlatformActorId.New(), TenantId.New(), null, later));
        _recommendations.LoseTheRaceFor.Add(raced);
        var savesBeforeTheSweep = _recommendations.SaveChangesCallCount;

        var expired = await new ExpireCollaborationRecommendationsHandler(
                _recommendations, NullLogger<ExpireCollaborationRecommendationsHandler>.Instance)
            .HandleAsync(new ExpireCollaborationRecommendationsCommand(later), default);

        Assert.Equal(1, expired);
        // Both due rows were tried — one per save — and the one that lost its race was not counted.
        Assert.Equal(savesBeforeTheSweep + 2, _recommendations.SaveChangesCallCount);
        Assert.Equal(RecommendationStatus.Expired, _recommendations.Rows.Single(r => r.Id == old).Status);
        // Not yet due: recommended AT `later`, so its own week has not run.
        Assert.Equal(RecommendationStatus.Open, _recommendations.Rows[^1].Status);
    }

    [Fact]
    public async Task ExpireSweep_BeforeAnyLifetimeHasRun_ExpiresNothing()
    {
        await FollowBothAsync();
        await RecommendAsync();

        var expired = await new ExpireCollaborationRecommendationsHandler(
                _recommendations, NullLogger<ExpireCollaborationRecommendationsHandler>.Instance)
            .HandleAsync(new ExpireCollaborationRecommendationsCommand(Now.AddDays(6)), default);

        Assert.Equal(0, expired);
    }

    [Fact]
    public async Task Supersede_ClosesEveryOpenRecommendationForThePair_InBothDirections_AndNoOthers()
    {
        await FollowBothAsync();
        await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        await RecommendAsync(RecommendationDirection.PractitionerToStudio);
        var otherStudio = TenantId.New();
        await _edges.AddFollowAsync(FollowEdge.Open(_recommender, FollowedRef.ForStudio(otherStudio)), default);
        await RecommendAsync(studio: otherStudio);

        var closed = await new SupersedeCollaborationRecommendationsHandler(
                _recommendations, NullLogger<SupersedeCollaborationRecommendationsHandler>.Instance, new FixedClock(Now.AddDays(1)))
            .HandleAsync(new SupersedeCollaborationRecommendationsCommand(_studio.Value, _practitioner), default);

        Assert.Equal(2, closed);
        Assert.Equal(2, _recommendations.Rows.Count(r => r.Status == RecommendationStatus.Superseded));
        Assert.Equal(otherStudio.Value, _recommendations.Rows.Single(r => r.Status == RecommendationStatus.Open).StudioId);
    }

    [Fact]
    public async Task GetMine_ReturnsOnlyTheCallersRecommendations_NewestFirst()
    {
        await FollowBothAsync();
        await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        var later = new FixedClock(Now.AddHours(2));
        await new RecommendCollaborationHandler(_recommendations, _edges, _collaborations, later).HandleAsync(
            new RecommendCollaborationCommand(_recommender, RecommendationDirection.PractitionerToStudio, _practitioner, _studio, null), default);
        _recommendations.Seed(CollaborationRecommendation.Recommend(
            PlatformActorId.New(), RecommendationDirection.StudioToPractitioner, _practitioner, _studio, null, Now));

        var mine = await new GetMyCollaborationRecommendationsHandler(_recommendations)
            .HandleAsync(new GetMyCollaborationRecommendationsQuery(_recommender), default);

        Assert.Equal(2, mine.Count);
        Assert.Equal(RecommendationDirection.PractitionerToStudio, mine[0].Direction);
        Assert.Equal(RecommendationDirection.StudioToPractitioner, mine[1].Direction);
    }

    // INV-REL-013 — a recommendation never creates or alters a StudioCollaboration. It holds by construction, and
    // this is what makes it fail when it stops holding: Relationships must not reference Practitioner (so it has
    // no collaboration type to write), and the one door into it must stay read-only.
    [Fact]
    public void ARecommendationCannotWriteAStudioCollaboration_RelationshipsReferencesNoPractitionerAssembly_AndTheProbeOnlyReads()
    {
        foreach (var assembly in new[] { typeof(RecommendCollaborationHandler).Assembly, typeof(CollaborationRecommendation).Assembly })
        {
            Assert.DoesNotContain(
                assembly.GetReferencedAssemblies(),
                name => name.Name!.StartsWith("FlowOS.Modules.Practitioner", StringComparison.Ordinal));
        }

        var probeMethods = typeof(IStudioCollaborationProbe).GetMethods();
        var read = Assert.Single(probeMethods);
        Assert.Equal(nameof(IStudioCollaborationProbe.GetLivenessAsync), read.Name);
        Assert.Equal(typeof(Task<StudioCollaborationLiveness>), read.ReturnType);
    }

    [Fact]
    public async Task Recommend_ConsultsTheCollaborationProbeOnce_AndNothingElseIsAskedOfPractitioner()
    {
        await FollowBothAsync();

        await RecommendAsync();

        Assert.Equal(1, _collaborations.Calls);
    }

    [Fact]
    public async Task GetForRecipient_ToThePractitioner_ForAnOpenStudioToPractitionerRecommendation_ReturnsIt()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.StudioToPractitioner);

        var found = await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(id, _practitioner), default);

        Assert.NotNull(found);
        Assert.Equal(_recommender, found.RecommenderId);
        Assert.Equal(_studio.Value, found.StudioId);
    }

    [Fact]
    public async Task GetForRecipient_ByAnyHostOfTheStudio_ForAPractitionerToStudioRecommendation_ReturnsIt()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.PractitionerToStudio);
        var host = PlatformActorId.New();
        _hosts.Hosts.Add((host, _studio));

        Assert.NotNull(await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(id, host), default));
    }

    [Fact]
    public async Task GetForRecipient_ByTheRecommenderAStrangerOrTheWrongSide_ReturnsNothing()
    {
        await FollowBothAsync();
        var toPractitioner = await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        var toStudio = await RecommendAsync(RecommendationDirection.PractitionerToStudio);
        var hostOfAnotherStudio = PlatformActorId.New();
        _hosts.Hosts.Add((hostOfAnotherStudio, TenantId.New()));

        Assert.Null(await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(toPractitioner, _recommender), default));
        Assert.Null(await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(toPractitioner, PlatformActorId.New()), default));
        Assert.Null(await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(toStudio, _practitioner), default));
        Assert.Null(await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(toStudio, hostOfAnotherStudio), default));
    }

    [Fact]
    public async Task GetForRecipient_ForAnUnknownId_ReturnsNothing()
        => Assert.Null(await RecipientHandler().HandleAsync(
            new GetRecommendationForRecipientQuery(CollaborationRecommendationId.New(), _practitioner), default));

    [Fact]
    public async Task GetForRecipient_ForARecommendationNoLongerOpen_ReturnsNothing()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        _recommendations.Rows.Single(r => r.Id == id).Dismiss(Now.AddHours(1));

        Assert.Null(await RecipientHandler().HandleAsync(new GetRecommendationForRecipientQuery(id, _practitioner), default));
    }

    [Fact]
    public async Task GetForRecipient_PastItsLifetime_ReturnsNothing_EvenBeforeTheSweepClosesIt()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        var late = new GetRecommendationForRecipientHandler(
            _recommendations, _hosts, new FixedClock(Now + CollaborationRecommendation.OpenLifetime));

        Assert.Null(await late.HandleAsync(new GetRecommendationForRecipientQuery(id, _practitioner), default));
    }

    [Fact]
    public async Task Dismiss_Twice_IsRefusedTheSecondTime()
    {
        await FollowBothAsync();
        var id = await RecommendAsync(RecommendationDirection.StudioToPractitioner);
        await DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(id, _practitioner), default);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => DismissHandler().HandleAsync(new DismissCollaborationRecommendationCommand(id, _practitioner), default));
    }

    private GetRecommendationForRecipientHandler RecipientHandler() => new(_recommendations, _hosts, new FixedClock(Now.AddHours(1)));

    private DismissCollaborationRecommendationHandler DismissHandler() => new(_recommendations, _hosts, new FixedClock(Now.AddHours(1)));

    private sealed class FakeCollaborationProbe : IStudioCollaborationProbe
    {
        public Dictionary<(TenantId Studio, PlatformActorId Practitioner), StudioCollaborationLiveness> Live { get; } = [];
        public int Calls { get; private set; }

        public Task<StudioCollaborationLiveness> GetLivenessAsync(TenantId studio, PlatformActorId practitioner, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Live.GetValueOrDefault((studio, practitioner), StudioCollaborationLiveness.None));
        }
    }

    private sealed class FakeHostProbe : IStudioHostProbe
    {
        public HashSet<(PlatformActorId Actor, TenantId Studio)> Hosts { get; } = [];

        public Task<bool> IsHostAsync(PlatformActorId actor, TenantId studio, CancellationToken cancellationToken)
            => Task.FromResult(Hosts.Contains((actor, studio)));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
