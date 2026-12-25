using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.LearningPaths.Domain;

// #6305, DEC-137 — the merge step against a real database, where the retired actor's Guid is ALSO a studio's
// tenant and a CRM client's id. Only the kind separates those rows, so only a real query shows a predicate
// that forgot it (the ADR-0019 collision PlanOwnerIsolationTests covers for the reads).
[Trait("Category", "RequiresContainer")]
[Collection(LearningPathsPostgresCollection.Name)]
public sealed class MoveLearningPathsOnMergeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"lp_merge_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private LearningPathsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<LearningPathsDbContext>().UseNpgsql(_connectionString).Options);

    private static LearningPath Published(PlanOwner owner, string slug)
    {
        var path = LearningPath.Create(owner, slug, "Plan", Now);
        path.AddStep("Lesson", null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    [Fact]
    public async Task Merge_MovesOnlyTheRetiredActorsRows_NeverTheStudioOrClientSharingItsGuid()
    {
        var shared = Guid.NewGuid();
        var retired = PlatformActorId.From(shared);
        var survivor = PlatformActorId.From(Guid.NewGuid());
        var teacherPlan = Published(PlanOwner.Practitioner(retired), "breath");
        var survivorsOwnPlan = Published(PlanOwner.Practitioner(survivor), "breath");
        var studioPlan = Published(PlanOwner.Studio(new TenantId(shared)), "breath");
        var otherTeacherPlan = Published(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())), "posture");
        var studentInTeacherPlan = Enrollment.Enrol(teacherPlan, EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid())), Now);
        var retiredAsStudent = Enrollment.Enrol(otherTeacherPlan, EnrollmentSubject.OfActor(retired), Now);
        var clientWithTheSameGuid = Enrollment.Enrol(studioPlan, EnrollmentSubject.OfClient(shared), Now);
        await using (var ctx = NewContext())
        {
            ctx.AddRange(teacherPlan, survivorsOwnPlan, studioPlan, otherTeacherPlan);
            ctx.AddRange(studentInTeacherPlan, retiredAsStudent, clientWithTheSameGuid);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = NewContext())
        {
            await new MoveLearningPathsOnMergeHandler(new LearningPathRepository(ctx), new EnrollmentRepository(ctx))
                .HandleAsync(new MoveLearningPathsOnMergeCommand(survivor.Value, retired.Value), CancellationToken.None);
        }

        await using var read = NewContext();
        var plans = await read.LearningPaths.AsNoTracking().ToDictionaryAsync(p => p.Id);
        Assert.Equal(PlanOwner.Practitioner(survivor), plans[teacherPlan.Id].Owner);
        Assert.Equal($"breath-{teacherPlan.Id.Value.ToString("N")[..8]}", plans[teacherPlan.Id].Slug);
        Assert.Equal("breath", plans[survivorsOwnPlan.Id].Slug);
        Assert.Equal(PlanOwner.Studio(new TenantId(shared)), plans[studioPlan.Id].Owner);

        var enrollments = await read.Enrollments.AsNoTracking().ToDictionaryAsync(e => e.Id);
        Assert.Equal(PlanOwner.Practitioner(survivor), enrollments[studentInTeacherPlan.Id].PlanOwner);
        Assert.Equal(EnrollmentSubject.OfActor(survivor), enrollments[retiredAsStudent.Id].Subject);
        Assert.Equal(EnrollmentSubject.OfClient(shared), enrollments[clientWithTheSameGuid.Id].Subject);
        Assert.Equal(PlanOwner.Studio(new TenantId(shared)), enrollments[clientWithTheSameGuid.Id].PlanOwner);
    }
}
