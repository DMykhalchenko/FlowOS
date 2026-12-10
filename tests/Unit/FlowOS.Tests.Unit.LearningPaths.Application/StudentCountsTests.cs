using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

public class StudentCountsTests
{
    private static readonly PlanOwner Owner = PlanOwner.Studio(TenantId.New());
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static LearningPath Plan(PlanOwner owner, string slug)
    {
        var path = LearningPath.Create(owner, slug, slug, Now);
        path.AddStep("Step 1", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    [Fact]
    public async Task CountsTheStudentsOfEachPlan_NotTheWithdrawn_NotAnotherOwnersPlan()
    {
        var yoga = Plan(Owner, "yoga");
        var empty = Plan(Owner, "empty");
        var other = Plan(PlanOwner.Studio(TenantId.New()), "other");
        var gone = Enrollment.Enrol(yoga, EnrollmentSubject.OfClient(Guid.NewGuid()), Now);
        gone.Withdraw(Now);
        var repo = new FakeEnrollmentRepository(
            Enrollment.Enrol(yoga, EnrollmentSubject.OfClient(Guid.NewGuid()), Now),
            Enrollment.Enrol(yoga, EnrollmentSubject.OfClient(Guid.NewGuid()), Now),
            gone,
            Enrollment.Enrol(other, EnrollmentSubject.OfClient(Guid.NewGuid()), Now));

        var counts = await new GetStudentCountsForOwnerQueryHandler(repo)
            .HandleAsync(new GetStudentCountsForOwnerQuery(Owner), CancellationToken.None);

        Assert.Equal(2, counts[yoga.Id.Value]);
        Assert.False(counts.ContainsKey(empty.Id.Value));
        Assert.False(counts.ContainsKey(other.Id.Value));
    }
}
