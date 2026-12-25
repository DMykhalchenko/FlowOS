using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.LearningPaths.Domain;

// DEC-146 (item 5 is DEC-154's) — a CRM ClientId and a PlatformActorId share enrollments.subject_id, and a studio's TenantId and
// a teacher's PlatformActorId share learning_paths.owner_id. Every test below uses ONE Guid in both roles:
// that is the ADR-0019 collision case, and only a real database can show a predicate that forgot the kind.
[Trait("Category", "RequiresContainer")]
[Collection(LearningPathsPostgresCollection.Name)]
public sealed class PlanOwnerIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"lp_owner_isolation_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private LearningPathsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<LearningPathsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task MigrateAsync()
    {
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    private static LearningPath Published(PlanOwner owner, string slug = "intro")
    {
        var path = LearningPath.Create(owner, slug, "Intro", Now);
        path.AddStep("Lesson", null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    private async Task SaveAsync(params object[] aggregates)
    {
        await using var ctx = NewContext();
        foreach (var aggregate in aggregates)
            ctx.Add(aggregate);
        await ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task OneGuid_AsAStudioAndAsATeacher_OwnsTwoDistinctPlans()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var studio = PlanOwner.Studio(new TenantId(shared));
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(shared));
        var studioPlan = Published(studio);
        var teacherPlan = Published(teacher);

        // Same slug under both owners: the unique index is per (kind, id), so neither insert collides.
        await SaveAsync(studioPlan, teacherPlan);

        await using var ctx = NewContext();
        var repo = new LearningPathRepository(ctx);
        Assert.Equal(studioPlan.Id, (await repo.FindBySlugAsync(studio, "intro", CancellationToken.None))?.Id);
        Assert.Equal(teacherPlan.Id, (await repo.FindBySlugAsync(teacher, "intro", CancellationToken.None))?.Id);
        Assert.Null(await repo.FindAsync(studioPlan.Id, teacher, CancellationToken.None));
        Assert.Null(await repo.FindAsync(teacherPlan.Id, studio, CancellationToken.None));

        var (studioItems, studioTotal) = await repo.GetPagedAsync(studio, null, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 10), CancellationToken.None);
        Assert.Equal(1, studioTotal);
        Assert.Equal(studioPlan.Id, Assert.Single(studioItems).Id);

        var reloadedTeacherPlan = await repo.FindAsync(teacherPlan.Id, teacher, CancellationToken.None);
        Assert.NotNull(reloadedTeacherPlan);
        Assert.Null(reloadedTeacherPlan.TenantId);
    }

    [Fact]
    public async Task SameSlug_TwiceUnderOneOwner_IsRejectedByTheDatabase()
    {
        await MigrateAsync();
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        await SaveAsync(Published(teacher, "same"));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(Published(teacher, "same")));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [Fact]
    public async Task OneGuid_AsAClientAndAsAnActor_AreTwoSubjects_ThatNoReadConfuses()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var tenant = TenantId.New();
        var studioPlan = Published(PlanOwner.Studio(tenant));
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var teacherPlan = Published(teacher);
        var asClient = EnrollmentSubject.OfClient(shared);
        var asActor = EnrollmentSubject.OfActor(PlatformActorId.From(shared));
        var clientEnrollment = Enrollment.Enrol(studioPlan, asClient, Now);
        var actorEnrollment = Enrollment.Enrol(teacherPlan, asActor, Now);
        await SaveAsync(studioPlan, teacherPlan, clientEnrollment, actorEnrollment);

        await using var ctx = NewContext();
        var repo = new EnrollmentRepository(ctx);

        var acrossTenants = await repo.GetForSubjectsAsync([asClient], CancellationToken.None);
        Assert.Equal(clientEnrollment.Id, Assert.Single(acrossTenants).Id);

        // #6306 — the same shared Guid, queried as the ACTOR subject, must find only the actor's own
        // enrollment: the kind-qualified predicate is what GetForSubjectsAsync replaced a bare
        // Guid-set query specifically to guarantee.
        var forActorSubject = await repo.GetForSubjectsAsync([asActor], CancellationToken.None);
        Assert.Equal(actorEnrollment.Id, Assert.Single(forActorSubject).Id);

        var forBoth = await repo.GetForSubjectsAsync([asClient, asActor], CancellationToken.None);
        Assert.Equal(2, forBoth.Count);

        Assert.Equal(clientEnrollment.Id, Assert.Single(await repo.GetBySubjectAsync(PlanOwner.Studio(tenant), asClient, CancellationToken.None)).Id);
        Assert.Equal(actorEnrollment.Id, Assert.Single(await repo.GetBySubjectAsync(teacher, asActor, CancellationToken.None)).Id);
        Assert.Empty(await repo.GetBySubjectAsync(teacher, asClient, CancellationToken.None));

        Assert.Equal(actorEnrollment.Id, (await repo.FindActiveAsync(teacherPlan.Id, asActor, CancellationToken.None))?.Id);
        Assert.Null(await repo.FindActiveAsync(teacherPlan.Id, asClient, CancellationToken.None));

        Assert.Null(await repo.FindAsync(actorEnrollment.Id, PlanOwner.Studio(tenant), CancellationToken.None));
        var reloaded = await repo.FindAsync(actorEnrollment.Id, teacher, CancellationToken.None);
        Assert.NotNull(reloaded);
        Assert.Equal(asActor, reloaded.Subject);
        Assert.Null(reloaded.TenantId);
    }

    [Fact]
    public async Task CheckConstraint_RejectsAStudioPlanWhoseTenantIsNotItsOwner()
    {
        await MigrateAsync();
        await using var ctx = NewContext();

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO learning_paths.learning_paths (id, tenant_id, owner_kind, owner_id, slug, title, status, created_at, updated_at) "
            + "VALUES ({0}, {1}, 'Studio', {2}, 's', 't', 'Draft', now(), now())",
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [Fact]
    public async Task CheckConstraint_RejectsAClientSubjectOnATeacherPlan()
    {
        await MigrateAsync();
        var teacherPlan = Published(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())));
        await SaveAsync(teacherPlan);
        await using var ctx = NewContext();

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO learning_paths.enrollments (id, tenant_id, learning_path_id, plan_owner_kind, plan_owner_id, subject_kind, subject_id, status, enrolled_at) "
            + "VALUES ({0}, NULL, {1}, 'Practitioner', {2}, 'Client', {3}, 'Active', now())",
            Guid.NewGuid(), teacherPlan.Id.Value, teacherPlan.OwnerId, Guid.NewGuid()));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [Fact]
    public async Task Migration_BackfillsEveryExistingRow_AsAStudioPlanAndAClientEnrolment()
    {
        await using (var ctx = NewContext())
            await ctx.GetService<IMigrator>().MigrateAsync("20260610133611_AddEnrollment");

        var tenant = Guid.NewGuid();
        var client = Guid.NewGuid();
        var pathId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();
        await using (var ctx = NewContext())
        {
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO learning_paths.learning_paths (id, tenant_id, slug, title, status, created_at, updated_at) "
                + "VALUES ({0}, {1}, 'legacy', 'Legacy', 'Published', now(), now())", pathId, tenant);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO learning_paths.enrollments (id, tenant_id, learning_path_id, client_id, status, enrolled_at) "
                + "VALUES ({0}, {1}, {2}, {3}, 'Active', now())", enrollmentId, tenant, pathId, client);
        }

        await MigrateAsync();

        await using var read = NewContext();
        var path = await new LearningPathRepository(read).FindAsync(new LearningPathId(pathId), PlanOwner.Studio(new TenantId(tenant)), CancellationToken.None);
        Assert.NotNull(path);
        Assert.Equal(new TenantId(tenant), path.TenantId);
        var enrollment = await new EnrollmentRepository(read).FindAsync(new EnrollmentId(enrollmentId), PlanOwner.Studio(new TenantId(tenant)), CancellationToken.None);
        Assert.NotNull(enrollment);
        Assert.Equal(EnrollmentSubject.OfClient(client), enrollment.Subject);
        Assert.Equal(client, enrollment.ClientId);
    }
}
