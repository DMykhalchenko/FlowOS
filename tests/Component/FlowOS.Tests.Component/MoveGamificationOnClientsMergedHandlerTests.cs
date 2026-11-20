using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7486 / DEC-277 item 5, the owner's rule of 20.11: what the retired client earned follows the person onto the survivor; an award with the SAME key is not doubled —
// the survivor's wins, and the retired one stays on the tombstone.
public sealed class MoveGamificationOnClientsMergedHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Survivor = Guid.NewGuid();
    private static readonly Guid Retired = Guid.NewGuid();
    private static readonly GamificationSubject RetiredSubject = GamificationSubject.OfClient(Retired);
    private static readonly GamificationSubject SurvivorSubject = GamificationSubject.OfClient(Survivor);

    private readonly IGamificationClientMergeStore _store = Substitute.For<IGamificationClientMergeStore>();
    private readonly IAchievementRepository _achievements = Substitute.For<IAchievementRepository>();
    private readonly IPointTransactionRepository _points = Substitute.For<IPointTransactionRepository>();
    private readonly IRewardGrantRepository _grants = Substitute.For<IRewardGrantRepository>();
    private readonly IAttendedVisitRepository _visits = Substitute.For<IAttendedVisitRepository>();

    public MoveGamificationOnClientsMergedHandlerTests()
    {
        _store.GetAchievementsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<Achievement>)[]);
        _store.GetPointsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PointTransaction>)[]);
        _store.GetGrantsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<RewardGrant>)[]);
        _store.GetVisitsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<AttendedVisit>)[]);
    }

    private Task<MoveGamificationOnClientsMergedResult> Run() =>
        new MoveGamificationOnClientsMergedHandler(_store, _achievements, _points, _grants, _visits)
            .HandleAsync(new MoveGamificationOnClientsMergedCommand(Tenant, Survivor, Retired), CancellationToken.None);

    [Fact]
    public async Task EverythingTheRetiredClientEarned_MovesToTheSurvivor_AndIsSavedOnce()
    {
        var achievement = Achievement.Create(Tenant, RetiredSubject, AchievementType.FirstAttendance);
        var points = PointTransaction.Award(Tenant, RetiredSubject, 10, "learning:e1:step:1", "step", Now);
        var grant = RewardGrant.Grant(Tenant, RetiredSubject, RewardId.New(), 5, "grant:1", Now);
        var visit = AttendedVisit.Record(RewardOwner.Studio(Tenant), RetiredSubject, Guid.NewGuid(), Now, Now);
        _store.GetAchievementsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<Achievement>)[achievement]);
        _store.GetPointsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PointTransaction>)[points]);
        _store.GetGrantsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<RewardGrant>)[grant]);
        _store.GetVisitsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<AttendedVisit>)[visit]);

        var result = await Run();

        Assert.Equal(new MoveGamificationOnClientsMergedResult(4, 0), result);
        Assert.All(new object[] { achievement.Subject, points.Subject, grant.Subject, visit.Subject }, s => Assert.Equal(SurvivorSubject, s));
        await _store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAwardWithTheSameKeyTheSurvivorHolds_IsNotDoubled_AndStaysOnTheTombstone()
    {
        var achievement = Achievement.Create(Tenant, RetiredSubject, AchievementType.FirstAttendance);
        var duplicatePoints = PointTransaction.Award(Tenant, RetiredSubject, 10, "occurrence:o1", "visit", Now);
        var distinctPoints = PointTransaction.Award(Tenant, RetiredSubject, 7, "learning:e2:step:1", "step", Now);
        _store.GetAchievementsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<Achievement>)[achievement]);
        _store.GetPointsOfClientAsync(Tenant, Retired, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PointTransaction>)[duplicatePoints, distinctPoints]);
        _achievements.FindAsync(Tenant, SurvivorSubject, AchievementType.FirstAttendance, Arg.Any<CancellationToken>())
            .Returns(Achievement.Create(Tenant, SurvivorSubject, AchievementType.FirstAttendance));
        _points.ExistsBySourceAsync(Tenant, SurvivorSubject, "occurrence:o1", Arg.Any<CancellationToken>()).Returns(true);

        var result = await Run();

        Assert.Equal(new MoveGamificationOnClientsMergedResult(1, 2), result);
        Assert.Equal(RetiredSubject, achievement.Subject);
        Assert.Equal(RetiredSubject, duplicatePoints.Subject);
        Assert.Equal(SurvivorSubject, distinctPoints.Subject);
    }

    [Fact]
    public async Task NothingEarned_SavesNothing()
    {
        var result = await Run();

        Assert.Equal(new MoveGamificationOnClientsMergedResult(0, 0), result);
        await _store.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
