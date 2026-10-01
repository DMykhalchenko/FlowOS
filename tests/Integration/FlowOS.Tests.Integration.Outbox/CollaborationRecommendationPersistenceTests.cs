using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6776 / TRC-COLLAB-RECOMMEND-001 — CollaborationRecommendation against real PostgreSQL, where the partial unique
// index, the string-mapped enums, the xmin row version and the cross-module probe actually live.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class CollaborationRecommendationPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public CollaborationRecommendationPersistenceTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private PractitionerDbContext Practitioner() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static CollaborationRecommendation Fresh(
        PlatformActorId recommender, PlatformActorId practitioner, TenantId studio,
        RecommendationDirection direction = RecommendationDirection.StudioToPractitioner, DateTimeOffset? at = null)
        => CollaborationRecommendation.Recommend(recommender, direction, practitioner, studio, "a note", at ?? DateTimeOffset.UtcNow);

    private async Task<CollaborationRecommendation> SeedAsync(CollaborationRecommendation row)
    {
        await using var db = Relationships();
        await new EfCollaborationRecommendationRepository(db).AddAsync(row, default);
        await new EfCollaborationRecommendationRepository(db).SaveChangesAsync(default);
        return row;
    }

    private async Task<RecommendationStatus> StatusAsync(CollaborationRecommendationId id)
    {
        await using var db = Relationships();
        return (await db.CollaborationRecommendations.AsNoTracking().SingleAsync(r => r.Id == id)).Status;
    }

    private async Task<int> EventsAsync<TEvent>(CollaborationRecommendationId id)
    {
        await using var log = Log();
        var type = typeof(TEvent).FullName!;
        var idText = id.Value.ToString();
        return await log.Messages.CountAsync(m => m.EventType == type && m.Payload.Contains(idText));
    }

    [Fact]
    public async Task Recommendation_RoundTrips_WithEnumsStoredAsStrings()
    {
        var row = await SeedAsync(Fresh(PlatformActorId.New(), PlatformActorId.New(), TenantId.New(), RecommendationDirection.PractitionerToStudio));

        await using var db = Relationships();
        var stored = await db.CollaborationRecommendations.SingleAsync(r => r.Id == row.Id);
        Assert.Equal(RecommendationDirection.PractitionerToStudio, stored.Direction);
        Assert.Equal(RecommendationStatus.Open, stored.Status);
        var raw = await db.Database
            .SqlQuery<string>($"SELECT direction || '/' || status AS \"Value\" FROM relationships.collaboration_recommendations WHERE id = {row.Id.Value}")
            .SingleAsync();
        Assert.Equal("PractitionerToStudio/Open", raw);
    }

    [Fact]
    public async Task TheRecommendedEvent_ReachesTheOutbox_InTheSameCommit()
    {
        var row = await SeedAsync(Fresh(PlatformActorId.New(), PlatformActorId.New(), TenantId.New()));

        Assert.Equal(1, await EventsAsync<CollaborationRecommended>(row.Id));
    }

    // The race the handler's check cannot see: both writers passed it. The INDEX must refuse the second and answer
    // with the same code as the check, not with a raw DbUpdateException.
    [Fact]
    public async Task DuplicateOpenRecommendation_IsRefusedByTheIndex_WhenTheCheckIsBypassed()
    {
        var recommender = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        await SeedAsync(Fresh(recommender, practitioner, studio));

        await using var second = Relationships();
        var racing = new EfCollaborationRecommendationRepository(second);
        await racing.AddAsync(Fresh(recommender, practitioner, studio), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => racing.SaveChangesAsync(default));

        Assert.Equal(DomainErrorCodes.Relationships.DuplicateRecommendation, ex.Message);
        Assert.IsType<DbUpdateException>(ex.InnerException);
    }

    // Dismissed is the permanent block, held by the SAME index: a re-recommendation after Dismiss is refused even
    // when the application check is bypassed.
    [Fact]
    public async Task ReRecommendationAfterDismiss_IsRefusedByTheIndex_WhenTheCheckIsBypassed()
    {
        var recommender = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        var first = await SeedAsync(Fresh(recommender, practitioner, studio));
        await using (var db = Relationships())
        {
            var repo = new EfCollaborationRecommendationRepository(db);
            var tracked = (await repo.FindAsync(first.Id, default))!;
            tracked.Dismiss(DateTimeOffset.UtcNow);
            await repo.SaveChangesAsync(default);
        }

        await using var second = Relationships();
        var racing = new EfCollaborationRecommendationRepository(second);
        await racing.AddAsync(Fresh(recommender, practitioner, studio), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => racing.SaveChangesAsync(default));

        Assert.Equal(DomainErrorCodes.Relationships.DuplicateRecommendation, ex.Message);
    }

    // The index is partial: Expired and Superseded free the pair, and the other direction is a different key.
    [Fact]
    public async Task ExpiredOrSupersededRow_DoesNotBlockTheSamePairAgain_AndNeitherDoesTheOtherDirection()
    {
        var recommender = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        var old = await SeedAsync(Fresh(recommender, practitioner, studio, at: DateTimeOffset.UtcNow.AddDays(-8)));
        await using (var db = Relationships())
        {
            var repo = new EfCollaborationRecommendationRepository(db);
            (await repo.FindAsync(old.Id, default))!.Expire(DateTimeOffset.UtcNow);
            await repo.SaveChangesAsync(default);
        }

        await SeedAsync(Fresh(recommender, practitioner, studio));
        await SeedAsync(Fresh(recommender, practitioner, studio, RecommendationDirection.PractitionerToStudio));

        await using var read = Relationships();
        Assert.Equal(3, await read.CollaborationRecommendations.CountAsync(r => r.RecommenderId == recommender));
    }

    [Fact]
    public async Task Queries_AnswerDedupAndCap_PerRecipientAndDirection()
    {
        var recommender = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        await SeedAsync(Fresh(recommender, practitioner, studioA));
        await SeedAsync(Fresh(recommender, practitioner, studioB));
        await SeedAsync(Fresh(recommender, PlatformActorId.New(), studioA, RecommendationDirection.PractitionerToStudio));

        await using var db = Relationships();
        var repo = new EfCollaborationRecommendationRepository(db);
        Assert.True(await repo.HasOpenOrDismissedAsync(recommender, RecommendationDirection.StudioToPractitioner, studioA.Value, practitioner, default));
        Assert.False(await repo.HasOpenOrDismissedAsync(recommender, RecommendationDirection.PractitionerToStudio, studioA.Value, practitioner, default));
        Assert.Equal(2, await repo.CountOpenToRecipientAsync(recommender, RecommendationDirection.StudioToPractitioner, practitioner.Value, default));
        Assert.Equal(1, await repo.CountOpenToRecipientAsync(recommender, RecommendationDirection.PractitionerToStudio, studioA.Value, default));
        Assert.Equal(0, await repo.CountOpenToRecipientAsync(PlatformActorId.New(), RecommendationDirection.StudioToPractitioner, practitioner.Value, default));
    }

    [Fact]
    public async Task ExpirySweep_ExpiresOnlyOpenRowsOlderThanTheLifetime_AndWritesTheEventOnce()
    {
        var practitioner = PlatformActorId.New();
        var lapsed = await SeedAsync(Fresh(PlatformActorId.New(), practitioner, TenantId.New(), at: DateTimeOffset.UtcNow.AddDays(-8)));
        var live = await SeedAsync(Fresh(PlatformActorId.New(), practitioner, TenantId.New(), at: DateTimeOffset.UtcNow.AddDays(-2)));

        await using (var db = Relationships())
            await new ExpireCollaborationRecommendationsHandler(
                    new EfCollaborationRecommendationRepository(db), NullLogger<ExpireCollaborationRecommendationsHandler>.Instance)
                .HandleAsync(new ExpireCollaborationRecommendationsCommand(DateTimeOffset.UtcNow), default);

        Assert.Equal(RecommendationStatus.Expired, await StatusAsync(lapsed.Id));
        Assert.Equal(1, await EventsAsync<CollaborationRecommendationExpired>(lapsed.Id));
        Assert.Equal(RecommendationStatus.Open, await StatusAsync(live.Id));
        Assert.Equal(0, await EventsAsync<CollaborationRecommendationExpired>(live.Id));
    }

    // Two writers load the same Open row in separate scopes; the second commit must lose rather than overwrite, and
    // the event must be raised once.
    [Fact]
    public async Task TwoWritersClosingTheSameRow_RaiseTheEventOnce()
    {
        var row = await SeedAsync(Fresh(PlatformActorId.New(), PlatformActorId.New(), TenantId.New(), at: DateTimeOffset.UtcNow.AddDays(-8)));

        await using var a = Relationships();
        await using var b = Relationships();
        var repoA = new EfCollaborationRecommendationRepository(a);
        var repoB = new EfCollaborationRecommendationRepository(b);
        var inA = (await repoA.FindAsync(row.Id, default))!;
        var inB = (await repoB.FindAsync(row.Id, default))!;
        inA.Expire(DateTimeOffset.UtcNow);
        inB.Supersede(DateTimeOffset.UtcNow);

        Assert.True(await repoA.TrySaveConcurrentlyAsync(inA, default));
        Assert.False(await repoB.TrySaveConcurrentlyAsync(inB, default));

        Assert.Equal(RecommendationStatus.Expired, await StatusAsync(row.Id));
        Assert.Equal(1, await EventsAsync<CollaborationRecommendationExpired>(row.Id));
        Assert.Equal(0, await EventsAsync<CollaborationRecommendationSuperseded>(row.Id));
    }

    [Fact]
    public async Task Supersede_ClosesEveryOpenRowOfThePair_InBothDirections_AndNoOtherPair()
    {
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        var forward = await SeedAsync(Fresh(PlatformActorId.New(), practitioner, studio));
        var backward = await SeedAsync(Fresh(PlatformActorId.New(), practitioner, studio, RecommendationDirection.PractitionerToStudio));
        var otherPair = await SeedAsync(Fresh(PlatformActorId.New(), practitioner, TenantId.New()));

        await using (var db = Relationships())
            await new SupersedeCollaborationRecommendationsHandler(
                    new EfCollaborationRecommendationRepository(db), NullLogger<SupersedeCollaborationRecommendationsHandler>.Instance)
                .HandleAsync(new SupersedeCollaborationRecommendationsCommand(studio.Value, practitioner), default);

        Assert.Equal(RecommendationStatus.Superseded, await StatusAsync(forward.Id));
        Assert.Equal(RecommendationStatus.Superseded, await StatusAsync(backward.Id));
        Assert.Equal(1, await EventsAsync<CollaborationRecommendationSuperseded>(forward.Id));
        Assert.Equal(RecommendationStatus.Open, await StatusAsync(otherPair.Id));
    }

    [Fact]
    public async Task Supersede_IsIdempotent_OnARedelivery()
    {
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        var row = await SeedAsync(Fresh(PlatformActorId.New(), practitioner, studio));

        for (var i = 0; i < 2; i++)
        {
            await using var db = Relationships();
            await new SupersedeCollaborationRecommendationsHandler(
                    new EfCollaborationRecommendationRepository(db), NullLogger<SupersedeCollaborationRecommendationsHandler>.Instance)
                .HandleAsync(new SupersedeCollaborationRecommendationsCommand(studio.Value, practitioner), default);
        }

        Assert.Equal(1, await EventsAsync<CollaborationRecommendationSuperseded>(row.Id));
    }

    [Fact]
    public async Task Anonymise_DetachesTheRecommenderFromEveryRow_KeepsTheRows_AndLeavesOthersAlone()
    {
        var recommender = PlatformActorId.New();
        var other = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var mineA = await SeedAsync(Fresh(recommender, practitioner, TenantId.New()));
        var mineB = await SeedAsync(Fresh(recommender, practitioner, TenantId.New(), RecommendationDirection.PractitionerToStudio));
        var theirs = await SeedAsync(Fresh(other, practitioner, TenantId.New()));

        await using (var db = Relationships())
        {
            var anonymised = await new AnonymiseCollaborationRecommendationsHandler(new EfCollaborationRecommendationRepository(db))
                .HandleAsync(new AnonymiseCollaborationRecommendationsCommand(recommender), default);
            Assert.Equal(2, anonymised);
        }

        await using var read = Relationships();
        Assert.False(await read.CollaborationRecommendations.AnyAsync(r => r.RecommenderId == recommender));
        Assert.All(
            await read.CollaborationRecommendations.AsNoTracking().Where(r => r.Id == mineA.Id || r.Id == mineB.Id).ToListAsync(),
            r => Assert.Null(r.Note));
        Assert.Equal(other, (await read.CollaborationRecommendations.AsNoTracking().SingleAsync(r => r.Id == theirs.Id)).RecommenderId);

        await using var again = Relationships();
        Assert.Equal(0, await new AnonymiseCollaborationRecommendationsHandler(new EfCollaborationRecommendationRepository(again))
            .HandleAsync(new AnonymiseCollaborationRecommendationsCommand(recommender), default));
    }

    // Several anonymised rows for one pair must not collide on the dedup index.
    [Fact]
    public async Task Anonymise_TwoRowsOfOnePairInDifferentStates_DoesNotTripTheIndex()
    {
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        var a = PlatformActorId.New();
        var b = PlatformActorId.New();
        await SeedAsync(Fresh(a, practitioner, studio));
        await SeedAsync(Fresh(b, practitioner, studio));

        foreach (var erased in new[] { a, b })
        {
            await using var db = Relationships();
            await new AnonymiseCollaborationRecommendationsHandler(new EfCollaborationRecommendationRepository(db))
                .HandleAsync(new AnonymiseCollaborationRecommendationsCommand(erased), default);
        }
    }

    [Fact]
    public async Task EmptinessProbe_IsNonZero_ForRecommenderAndPractitioner_AndZeroForAStranger()
    {
        var recommender = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        await SeedAsync(Fresh(recommender, practitioner, TenantId.New()));

        await using var read = Relationships();
        var probe = new CollaborationRecommendationEmptinessProbe(read);
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(recommender, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(practitioner, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    [Fact]
    public async Task StudioCollaborationProbe_ReportsNone_Invited_Established_PerPair()
    {
        var practitioner = PlatformActorId.New();
        var studio = TenantId.New();
        await using (var read = Practitioner())
            Assert.Equal(StudioCollaborationLiveness.None, await new StudioCollaborationProbe(read).GetLivenessAsync(studio, practitioner, default));

        var collaboration = StudioCollaboration.Invite(studio, practitioner, PractitionerProfileId.New(), CollaborationParty.Studio(studio));
        await using (var db = Practitioner())
        {
            db.StudioCollaborations.Add(collaboration);
            await db.SaveChangesAsync();
        }

        await using (var read = Practitioner())
        {
            var probe = new StudioCollaborationProbe(read);
            Assert.Equal(StudioCollaborationLiveness.Invited, await probe.GetLivenessAsync(studio, practitioner, default));
            Assert.Equal(StudioCollaborationLiveness.None, await probe.GetLivenessAsync(TenantId.New(), practitioner, default));
        }

        await using (var db = Practitioner())
        {
            var tracked = await db.StudioCollaborations.SingleAsync(c => c.Id == collaboration.Id);
            tracked.Accept(CollaborationParty.Practitioner(practitioner));
            await db.SaveChangesAsync();
        }

        await using (var read = Practitioner())
            Assert.Equal(StudioCollaborationLiveness.Established, await new StudioCollaborationProbe(read).GetLivenessAsync(studio, practitioner, default));

        await using (var db = Practitioner())
        {
            var tracked = await db.StudioCollaborations.SingleAsync(c => c.Id == collaboration.Id);
            tracked.End("test", CollaborationParty.Studio(studio));
            await db.SaveChangesAsync();
        }

        await using (var read = Practitioner())
            Assert.Equal(StudioCollaborationLiveness.None, await new StudioCollaborationProbe(read).GetLivenessAsync(studio, practitioner, default));
    }

    private async Task FollowAsync(PlatformActorId follower, FollowedRef followed)
    {
        await using var db = Relationships();
        var edges = new EfEdgeRepository(db);
        await edges.AddFollowAsync(FollowEdge.Open(follower, followed), default);
        await edges.SaveChangesAsync(default);
    }

    private async Task<CollaborationRecommendationId> RecommendAsync(
        PlatformActorId recommender, RecommendationDirection direction, PlatformActorId practitioner, TenantId studio)
    {
        await using var rel = Relationships();
        await using var prac = Practitioner();
        var handler = new RecommendCollaborationHandler(
            new EfCollaborationRecommendationRepository(rel), new EfEdgeRepository(rel), new StudioCollaborationProbe(prac));
        return await handler.HandleAsync(new RecommendCollaborationCommand(recommender, direction, practitioner, studio, "a note"), default);
    }

    // #6781: the whole path through the real handler — the follow gate, both directions, the outbox in the same
    // commit — and the isolation that matters for a platform-owned row: a recommendation for one studio never
    // touches another studio's pair.
    [Fact]
    public async Task RecommendHandler_WorksInBothDirections_EachReachingTheOutbox_AndOneStudiosPairNeverBlocksAnother()
    {
        var recommender = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        await FollowAsync(recommender, FollowedRef.ForActor(practitioner));
        await FollowAsync(recommender, FollowedRef.ForStudio(studioA));

        var toPractitioner = await RecommendAsync(recommender, RecommendationDirection.StudioToPractitioner, practitioner, studioA);
        var toStudio = await RecommendAsync(recommender, RecommendationDirection.PractitionerToStudio, practitioner, studioA);

        Assert.Equal(1, await EventsAsync<CollaborationRecommended>(toPractitioner));
        Assert.Equal(1, await EventsAsync<CollaborationRecommended>(toStudio));
        Assert.Equal(RecommendationStatus.Open, await StatusAsync(toPractitioner));

        var duplicate = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RecommendAsync(recommender, RecommendationDirection.StudioToPractitioner, practitioner, studioA));
        Assert.Equal(DomainErrorCodes.Relationships.DuplicateRecommendation, duplicate.Message);

        var notFollowed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RecommendAsync(recommender, RecommendationDirection.StudioToPractitioner, practitioner, studioB));
        Assert.Equal(DomainErrorCodes.Relationships.RecommendationUnavailable, notFollowed.Message);

        await FollowAsync(recommender, FollowedRef.ForStudio(studioB));
        var otherStudio = await RecommendAsync(recommender, RecommendationDirection.StudioToPractitioner, practitioner, studioB);
        Assert.Equal(RecommendationStatus.Open, await StatusAsync(otherStudio));
    }
}
