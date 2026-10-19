// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Gamification;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6571 (DEC-154 item 5) — Gamification's four consumers of LearningPaths' outbox events. The payload is the REAL event serialised the
// way DomainEventOutboxInterceptor does, so a renamed field breaks here and not in production. Under test: that the plan's owner and the
// enrollment's subject reach Gamification as its own RewardOwner and GamificationSubject, that a studio's client keeps its tenant and a
// teacher's student has none, the correlation key each award carries, and that a withdrawal reverses what the enrollment earned.
public sealed class GamificationLearningPlanHandlersTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 19, 15, 0, 0, TimeSpan.Zero);

    private sealed record Plan(TenantId? Tenant, PlanOwner Owner, EnrollmentSubject Subject, GamificationSubject Expected);

    private static Plan StudiosPlan()
    {
        var tenant = TenantId.New();
        var client = Guid.NewGuid();
        return new Plan(tenant, PlanOwner.Studio(tenant), EnrollmentSubject.OfClient(client), GamificationSubject.OfClient(client));
    }

    private static Plan TeachersPlan()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        return new Plan(null, PlanOwner.Practitioner(teacher), EnrollmentSubject.OfActor(student), GamificationSubject.OfActor(student));
    }

    public static TheoryData<bool> BothOwnerKinds => new() { true, false };

    private static Plan PlanOf(bool studio) => studio ? StudiosPlan() : TeachersPlan();

    private static OutboxMessage Message<T>(TenantId? tenant, T evt) where T : notnull =>
        OutboxMessage.For(tenant, typeof(T).FullName!, JsonSerializer.Serialize(evt, evt.GetType()), At);

    private static (IPointTransactionRepository Repo, List<PointTransaction> Added) Repo()
    {
        var repo = Substitute.For<IPointTransactionRepository>();
        var added = new List<PointTransaction>();
        repo.AddAsync(Arg.Do<PointTransaction>(added.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        return (repo, added);
    }

    // No rule of the owner's holds a badge in these cases: the grant repository only has to answer «nothing» to the withdrawal's read.
    private static IRewardGrantRepository NoGrants()
    {
        var grants = Substitute.For<IRewardGrantRepository>();
        grants.GetBySourcePrefixesAsync(Arg.Any<TenantId?>(), Arg.Any<GamificationSubject>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RewardGrant>>([]));
        return grants;
    }

    private static AwardForLearningPlanHandler Award(IPointTransactionRepository repo) =>
        new(new DefaultRewardRuleSource(), new AwardPointsHandler(repo), new GrantRuleBadgeHandler(NoGrants()));

    [Theory]
    [MemberData(nameof(BothOwnerKinds))]
    public async Task StudentEnrolled_AwardsTheEnrollingSubject_UnderTheEnrollmentsOwnKey(bool studio)
    {
        var plan = PlanOf(studio);
        var enrollment = EnrollmentId.New();
        var (repo, added) = Repo();
        var evt = new StudentEnrolled(plan.Tenant, plan.Owner, enrollment, LearningPathId.New(), plan.Subject, At);

        await new PointsOnStudentEnrolledHandler(Award(repo)).HandleAsync(Message(plan.Tenant, evt), CancellationToken.None);

        var tx = Assert.Single(added);
        Assert.Equal(plan.Tenant, tx.TenantId);
        Assert.Equal(plan.Expected, tx.Subject);
        Assert.Equal(DefaultRewardRuleSource.EnrolledPoints, tx.Delta);
        Assert.Equal($"enrolled:{enrollment.Value}", tx.Source);
    }

    [Theory]
    [MemberData(nameof(BothOwnerKinds))]
    public async Task StepCompleted_AwardsUnderTheStepsKey(bool studio)
    {
        var plan = PlanOf(studio);
        var enrollment = EnrollmentId.New();
        var step = StepId.New();
        var (repo, added) = Repo();
        var evt = new StepCompleted(plan.Tenant, plan.Owner, enrollment, LearningPathId.New(), plan.Subject, step, At);

        await new PointsOnStepCompletedHandler(Award(repo)).HandleAsync(Message(plan.Tenant, evt), CancellationToken.None);

        var tx = Assert.Single(added);
        Assert.Equal(plan.Tenant, tx.TenantId);
        Assert.Equal(plan.Expected, tx.Subject);
        Assert.Equal(DefaultRewardRuleSource.StepCompletedPoints, tx.Delta);
        Assert.Equal($"step:{enrollment.Value}:{step.Value}", tx.Source);
    }

    // #5246 — regression for the bug found in the deleted GamificationPointsAdapter: a fixed correlation label collides with every other
    // award of the subject (Gamification's uniqueness is per (tenant, subject, source)). Two different enrollments completing the
    // same step must carry distinct keys.
    [Fact]
    public async Task StepCompleted_TwoDifferentEnrollments_UseDistinctCorrelationKeys()
    {
        var plan = StudiosPlan();
        var step = StepId.New();
        var (repo, added) = Repo();
        var handler = new PointsOnStepCompletedHandler(Award(repo));

        await handler.HandleAsync(Message(plan.Tenant, new StepCompleted(
            plan.Tenant, plan.Owner, EnrollmentId.New(), LearningPathId.New(), plan.Subject, step, At)), CancellationToken.None);
        await handler.HandleAsync(Message(plan.Tenant, new StepCompleted(
            plan.Tenant, plan.Owner, EnrollmentId.New(), LearningPathId.New(), plan.Subject, step, At)), CancellationToken.None);

        Assert.Equal(2, added.Count);
        Assert.Equal(2, added.Select(x => x.Source).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(BothOwnerKinds))]
    public async Task EnrollmentCompleted_AwardsThePlanCompletion(bool studio)
    {
        var plan = PlanOf(studio);
        var enrollment = EnrollmentId.New();
        var (repo, added) = Repo();
        var evt = new EnrollmentCompleted(plan.Tenant, plan.Owner, enrollment, LearningPathId.New(), plan.Subject, At);

        await new PointsOnEnrollmentCompletedHandler(Award(repo)).HandleAsync(Message(plan.Tenant, evt), CancellationToken.None);

        var tx = Assert.Single(added);
        Assert.Equal(plan.Tenant, tx.TenantId);
        Assert.Equal(plan.Expected, tx.Subject);
        Assert.Equal(DefaultRewardRuleSource.PlanCompletedPoints, tx.Delta);
        Assert.Equal($"completed:{enrollment.Value}", tx.Source);
    }

    [Theory]
    [MemberData(nameof(BothOwnerKinds))]
    public async Task EnrollmentWithdrawn_ReversesWhatTheEnrollmentEarned_ForThatSubjectOnly(bool studio)
    {
        var plan = PlanOf(studio);
        var enrollment = EnrollmentId.New();
        var earned = new[]
        {
            PointTransaction.Award(plan.Tenant, plan.Expected, 10, $"enrolled:{enrollment.Value}", "enrolled", At),
            PointTransaction.Award(plan.Tenant, plan.Expected, 5, $"step:{enrollment.Value}:{Guid.NewGuid()}", "step_completed", At),
        };
        var (repo, added) = Repo();
        repo.GetBySourcePrefixesAsync(plan.Tenant, plan.Expected, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PointTransaction>>(earned));
        var evt = new EnrollmentWithdrawn(plan.Tenant, plan.Owner, enrollment, LearningPathId.New(), plan.Subject, At);

        await new PointsReversedOnEnrollmentWithdrawnHandler(new ReverseLearningPlanAwardsHandler(repo, NoGrants()))
            .HandleAsync(Message(plan.Tenant, evt), CancellationToken.None);

        Assert.Equal(2, added.Count);
        Assert.Equal([-10, -5], added.Select(x => x.Delta).Order().ToArray());
        Assert.All(added, x =>
        {
            Assert.Equal(plan.Tenant, x.TenantId);
            Assert.Equal(plan.Expected, x.Subject);
            Assert.StartsWith("reversal:", x.Source);
        });
        await repo.Received(1).GetBySourcePrefixesAsync(
            plan.Tenant, plan.Expected,
            Arg.Is<IReadOnlyList<string>>(p => p.SequenceEqual(LearningPlanSources.PrefixesOf(enrollment.Value))),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnrollmentWithdrawn_WithNothingEarned_ChangesNothing()
    {
        var plan = StudiosPlan();
        var (repo, added) = Repo();
        repo.GetBySourcePrefixesAsync(Arg.Any<TenantId?>(), Arg.Any<GamificationSubject>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PointTransaction>>([]));
        var evt = new EnrollmentWithdrawn(plan.Tenant, plan.Owner, EnrollmentId.New(), LearningPathId.New(), plan.Subject, At);

        await new PointsReversedOnEnrollmentWithdrawnHandler(new ReverseLearningPlanAwardsHandler(repo, NoGrants()))
            .HandleAsync(Message(plan.Tenant, evt), CancellationToken.None);

        Assert.Empty(added);
        await repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AStepCompletedMessageWithNoStep_IsRefusedAsUnreadable()
    {
        var plan = StudiosPlan();
        var (repo, _) = Repo();
        // The same payload without a StepId: the consumer must say so rather than award under a made-up key.
        var withoutStep = OutboxMessage.For(plan.Tenant, typeof(StepCompleted).FullName!,
            JsonSerializer.Serialize(new { TenantId = plan.Tenant, PlanOwner = plan.Owner, EnrollmentId = EnrollmentId.New(), Subject = plan.Subject }), At);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new PointsOnStepCompletedHandler(Award(repo)).HandleAsync(withoutStep, CancellationToken.None));

        Assert.Equal("outbox.step_completed_unreadable", ex.Message);
    }

    [Fact]
    public void EachConsumer_SubscribesToTheFullNameOfItsEvent()
    {
        var repo = Substitute.For<IPointTransactionRepository>();

        Assert.Equal(typeof(StudentEnrolled).FullName, new PointsOnStudentEnrolledHandler(Award(repo)).EventType);
        Assert.Equal(typeof(StepCompleted).FullName, new PointsOnStepCompletedHandler(Award(repo)).EventType);
        Assert.Equal(typeof(EnrollmentCompleted).FullName, new PointsOnEnrollmentCompletedHandler(Award(repo)).EventType);
        Assert.Equal(typeof(EnrollmentWithdrawn).FullName,
            new PointsReversedOnEnrollmentWithdrawnHandler(new ReverseLearningPlanAwardsHandler(repo, NoGrants())).EventType);
    }
}
