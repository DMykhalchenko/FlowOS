// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.LearningPaths.Domain;

// #11449 against a real database: a teacher's (or a studio's) plans read a draft above, then the newest edit, the id last (docs/ui/pages/me/feed/spec.md «Навчання»). It was
// `OrderByDescending(UpdatedAt)` alone over Skip/Take: a draft sat wherever its date put it, and two plans saved in one instant could be dropped or repeated by the page boundary.
// One save per plan, the highest id first: the provider sorts the inserts of a single SaveChanges by key, so a batch would land in id order and hide a missing tie-break.
[Trait("Category", "RequiresContainer")]
[Collection(LearningPathsPostgresCollection.Name)]
public sealed class LearningPathListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"lp_list_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private LearningPathsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<LearningPathsDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task APlansList_ReadsADraftFirst_ThenTheNewestEdit_TheIdBreaksATie_AndPagesDoNotOverlap()
    {
        var owner = PlanOwner.Practitioner(PlatformActorId.New());
        var n = 0;
        LearningPath New(DateTimeOffset at)
        {
            var path = LearningPath.Create(owner, $"plan-{n++}", "План", at);
            path.AddStep("Урок", null, isRequired: true, at);
            return path;
        }

        var draftOld = New(T0);
        var draftNew = New(T0.AddHours(3));
        var plans = new List<LearningPath> { draftOld, draftNew };
        for (var i = 0; i < 4; i++)
        {
            var published = New(T0.AddHours(1));
            published.Publish(T0.AddHours(2));
            plans.Add(published);
        }

        foreach (var plan in plans.OrderByDescending(p => p.Id.Value.ToString(), StringComparer.Ordinal))
        {
            await using var write = NewContext();
            write.Add(plan);
            await write.SaveChangesAsync();
        }

        await using var ctx = NewContext();
        var repository = new LearningPathRepository(ctx);
        var (all, total) = await repository.GetPagedAsync(owner, null, PageRequest.Of(1, 100), CancellationToken.None);
        var (first, _) = await repository.GetPagedAsync(owner, null, PageRequest.Of(1, 3), CancellationToken.None);
        var (second, _) = await repository.GetPagedAsync(owner, null, PageRequest.Of(2, 3), CancellationToken.None);
        var tiedByTheDatabase = await ctx.LearningPaths
            .Where(p => p.OwnerKind == owner.Kind && p.OwnerId == owner.Id && p.Status == LearningPathStatus.Published)
            .OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();

        Assert.Equal(6, total);
        Assert.Equal([draftNew.Id, draftOld.Id], all.Take(2).Select(p => p.Id));
        Assert.Equal(tiedByTheDatabase, all.Skip(2).Select(p => p.Id));
        Assert.Equal(all.Select(p => p.Id), [.. first.Select(p => p.Id), .. second.Select(p => p.Id)]);
    }
    // Pinned, not proven: the reads Include the progress, so EF appends the key to the ORDER BY itself and removing the explicit tie-break leaves this green.
    [Fact]
    public async Task EnrolmentsOfOneInstant_ReadTheIdAfterTheEnrolment_ForTheHolder()
    {
        var owner = PlanOwner.Practitioner(PlatformActorId.New());
        var student = PlatformActorId.New();
        var plans = Enumerable.Range(0, 4).Select(n =>
        {
            var path = LearningPath.Create(owner, $"enrol-{n}", "План", T0);
            path.AddStep("Урок", null, isRequired: true, T0);
            path.Publish(T0);
            return path;
        }).ToList();
        foreach (var plan in plans)
        {
            await using var write = NewContext();
            write.Add(plan);
            await write.SaveChangesAsync();
        }

        var enrolments = plans.Select(plan => Enrollment.Enrol(plan, EnrollmentSubject.OfActor(student), T0.AddDays(1)))
            .OrderByDescending(e => e.Id.Value.ToString(), StringComparer.Ordinal).ToList();
        foreach (var enrolment in enrolments)
        {
            await using var write = NewContext();
            write.Add(enrolment);
            await write.SaveChangesAsync();
        }

        await using var ctx = NewContext();
        var byTheDatabase = await ctx.Enrollments.Where(e => e.SubjectId == student.Value).OrderBy(e => e.Id).Select(e => e.Id).ToListAsync();
        var found = await new EnrollmentRepository(ctx).GetHeldByActorAsync(student, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(e => e.Id));
    }
}
