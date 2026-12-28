using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.LearningPaths.Domain;

// D20-L1 (DEC-246, #7395) — what only a real database shows: the ordered level names survive a round trip, the hours are rows that total
// on read, and the plan's row version refuses the second of two writers (a form change and a first enrolment).
[Trait("Category", "RequiresContainer")]
[Collection(LearningPathsPostgresCollection.Name)]
public sealed class PathFormPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlanOwner Owner = PlanOwner.Studio(TenantId.New());
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"lp_path_form_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private LearningPathsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<LearningPathsDbContext>().UseNpgsql(_connectionString).Options);

    private static LearningPath Published(PathFormSpec form, string slug = "plan")
    {
        var path = LearningPath.Create(Owner, slug, "Plan", Now, form);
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
    public async Task TheLevels_KeepTheirOrder_AndTheGoalAndTheLockSurvive()
    {
        var path = Published(PathFormSpec.Levelled(["Початковий", "Базовий", "Середній"]));
        await SaveAsync(path);
        await using (var ctx = NewContext())
        {
            var enrollment = Enrollment.Enrol(await ctx.LearningPaths.Include(p => p.Steps).SingleAsync(p => p.Id == path.Id), EnrollmentSubject.OfClient(Guid.NewGuid()), Now);
            ctx.Add(enrollment);
            await ctx.SaveChangesAsync();
        }

        await using var read = NewContext();
        var loaded = await read.LearningPaths.AsNoTracking().SingleAsync(p => p.Id == path.Id);

        Assert.Equal(PathForm.Levels, loaded.Form);
        Assert.Equal(["Початковий", "Базовий", "Середній"], loaded.Levels);
        Assert.Equal(Now, loaded.FirstEnrolledAt);
        Assert.True(loaded.IsFormLocked);
    }

    [Fact]
    public async Task APlanFromBeforeTheForm_ReadsAsSteps_WithNoLevels()
    {
        var path = Published(PathFormSpec.Steps);
        await SaveAsync(path);
        await using (var ctx = NewContext())
        {
            // The shape of a row written before the migration: the new columns hold what the migration's defaults gave them.
            await ctx.Database.ExecuteSqlRawAsync("UPDATE learning_paths.learning_paths SET form = 'Steps', levels = ARRAY[]::text[], hours_goal_minutes = NULL, first_enrolled_at = NULL");
        }

        await using var read = NewContext();
        var loaded = await read.LearningPaths.AsNoTracking().SingleAsync(p => p.Id == path.Id);

        Assert.Equal(PathForm.Steps, loaded.Form);
        Assert.Empty(loaded.Levels);
        Assert.Null(loaded.HoursGoalMinutes);
        Assert.False(loaded.IsFormLocked);
    }

    [Fact]
    public async Task TheHours_TotalOnRead_AndTheSameClassCannotBeStoredTwice()
    {
        var path = Published(PathFormSpec.Hourly(2400));
        await SaveAsync(path);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Guid.NewGuid()), Now);
        var occurrence = Guid.NewGuid();
        enrollment.RecordHours(occurrence, 90, Now);
        enrollment.RecordHours(Guid.NewGuid(), 60, Now);
        await SaveAsync(enrollment);

        await using (var read = NewContext())
        {
            var loaded = await read.Enrollments.AsNoTracking().SingleAsync(e => e.Id == enrollment.Id);
            Assert.Equal(150, loaded.HoursMinutes);
            Assert.Equal(PathForm.Hours, loaded.Form);
            Assert.Equal(2400, loaded.HoursGoalMinutes);
        }

        // Two writers each load the enrolment and record the SAME class: the key refuses the second row, the total never doubles.
        await using var first = NewContext();
        await using var second = NewContext();
        var a = await first.Enrollments.SingleAsync(e => e.Id == enrollment.Id);
        var b = await second.Enrollments.SingleAsync(e => e.Id == enrollment.Id);
        var otherClass = Guid.NewGuid();
        a.RecordHours(otherClass, 45, Now);
        b.RecordHours(otherClass, 45, Now);
        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());

        await using var after = NewContext();
        Assert.Equal(195, (await after.Enrollments.AsNoTracking().SingleAsync(e => e.Id == enrollment.Id)).HoursMinutes);
    }

    [Fact]
    public async Task AFormChange_AndAFirstEnrolment_CannotBothCommit()
    {
        var path = Published(PathFormSpec.Steps);
        await SaveAsync(path);

        await using var teacher = NewContext();
        await using var student = NewContext();
        var teacherView = await teacher.LearningPaths.Include(p => p.Steps).SingleAsync(p => p.Id == path.Id);
        var studentView = await student.LearningPaths.Include(p => p.Steps).SingleAsync(p => p.Id == path.Id);

        teacherView.ChangeForm(PathFormSpec.Levelled(["A", "B"]), Now);
        student.Add(Enrollment.Enrol(studentView, EnrollmentSubject.OfClient(Guid.NewGuid()), Now));

        await teacher.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => student.SaveChangesAsync());

        // The loser's retry reloads the plan as the winner left it — then enrols a student into the Levels form it now has.
        await using var retry = NewContext();
        var reloaded = await retry.LearningPaths.Include(p => p.Steps).SingleAsync(p => p.Id == path.Id);
        var enrollment = Enrollment.Enrol(reloaded, EnrollmentSubject.OfClient(Guid.NewGuid()), Now);
        retry.Add(enrollment);
        await retry.SaveChangesAsync();
        Assert.Equal(PathForm.Levels, enrollment.Form);
        Assert.Equal(0, enrollment.LevelIndex);
    }
}
