// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.People;

namespace FlowOS.Web.LearningPaths;

// ADR-0014: every operation resolves its handler from its own child scope, so two components on one
// circuit never share the circuit's LearningPathsDbContext.
public sealed class LearningPathClient : ILearningPathClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public LearningPathClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PublishedLearningPathDto?> GetPublishedAsync(
        TenantId tenantId, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublishedLearningPathQueryHandler>();
        return await handler.HandleAsync(new GetPublishedLearningPathQuery(PlanOwner.Studio(tenantId), slug), cancellationToken).ConfigureAwait(false);
    }

    // #11449 — the only caller is the enrol picker, which shows titles: the page the repository cuts (the newest) is listed by title, the id last.
    public async Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        var owned = await GetOwnedPathsAsync(PlanOwner.Studio(tenantId), statusFilter, page, cancellationToken).ConfigureAwait(false);
        return owned with { Items = [.. owned.Items.ByName(p => p.Title, p => p.Id)] };
    }

    public async Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
        PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOwnedLearningPathsQueryHandler>();
        return await handler.HandleAsync(new GetOwnedLearningPathsQuery(owner, statusFilter, page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
        TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var enrollments = await scope.ServiceProvider
            .GetRequiredService<GetEnrollmentsForLearningPathQueryHandler>()
            .HandleAsync(new GetEnrollmentsForLearningPathQuery(PlanOwner.Studio(tenantId), new LearningPathId(learningPathId)), cancellationToken)
            .ConfigureAwait(false);

        if (enrollments.Count == 0) return [];

        // One CRM read for the whole section — never one per row.
        var clients = await scope.ServiceProvider
            .GetRequiredService<GetClientsByIdsQueryHandler>()
            .HandleAsync(new GetClientsByIdsQuery(tenantId, [.. enrollments.Select(e => e.ClientId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var namesById = clients.ToDictionary(c => c.Id, c => $"{c.FirstName} {c.LastName}".Trim());

        return enrollments
            .Select(e =>
            {
                // The required-steps fraction — Enrollment.MarkStepComplete's own gate (IsRequired), not
                // the raw step count, so this read and the domain's "is this done" question never disagree.
                var required = e.Progress.Where(p => p.IsRequired).ToList();
                return new LearningPathEnrollmentView(
                    e.EnrollmentId, e.ClientId, namesById.GetValueOrDefault(e.ClientId),
                    e.Status, e.EnrolledAt, e.CompletedAt,
                    required.Count, required.Count(p => p.IsComplete));
            })
            .ToList();
    }

    public async Task<LearningPathDetailDto?> GetAsync(PlanOwner owner, Guid id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetLearningPathQueryHandler>()
            .HandleAsync(new GetLearningPathQuery(owner, new LearningPathId(id)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> CreateAsync(
        PlanOwner owner, string slug, string title, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CreateLearningPathHandler>()
            .HandleAsync(new CreateLearningPathCommand(owner, slug, title), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> CreateAsync(
        PlanOwner owner, string slug, string title, PathFormSpec form, EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CreateLearningPathHandler>()
            .HandleAsync(new CreateLearningPathCommand(owner, slug, title, form, audience, disciplineKey, secondDisciplineKey), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetAudienceNamesAsync(
        PlanOwner owner, IReadOnlyCollection<EnrollmentSubject> audiences, CancellationToken cancellationToken)
    {
        if (audiences.Count == 0)
            return new Dictionary<Guid, string>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var names = new Dictionary<Guid, string>();

        if (owner.Kind == PlanOwnerKind.Studio && owner.TenantId is { } tenant)
        {
            var clients = await sp.GetRequiredService<GetClientsByIdsQueryHandler>()
                .HandleAsync(new GetClientsByIdsQuery(tenant, [.. audiences.Select(a => a.Id).Distinct()]), cancellationToken).ConfigureAwait(false);
            foreach (var c in clients.Where(c => !c.IsErased))
                names[c.Id] = $"{c.FirstName} {c.LastName}".Trim();
            return names;
        }

        var students = sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>();
        var practitioners = sp.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>();
        foreach (var id in audiences.Select(a => a.Id).Distinct())
        {
            var actor = new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(id);
            var name = (await students.GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;
            if (string.IsNullOrWhiteSpace(name))
                name = (await practitioners.GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;
            if (!string.IsNullOrWhiteSpace(name))
                names[id] = name;
        }

        return names;
    }

    public async Task<IReadOnlyList<LearningPathEnrollmentView>> GetPlanStudentsAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
    {
        IReadOnlyList<EnrollmentProgressView> enrollments;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            enrollments = await scope.ServiceProvider.GetRequiredService<GetEnrollmentsForLearningPathQueryHandler>()
                .HandleAsync(new GetEnrollmentsForLearningPathQuery(owner, new LearningPathId(pathId)), cancellationToken).ConfigureAwait(false);
        }

        if (enrollments.Count == 0) return [];

        var kind = EnrollmentSubject.KindFor(owner.Kind);
        var names = await GetAudienceNamesAsync(owner, [.. enrollments.Select(e => new EnrollmentSubject(kind, e.SubjectId)).DistinctBy(a => a.Id)], cancellationToken).ConfigureAwait(false);

        return [.. enrollments.Select(e =>
        {
            var required = e.Progress.Where(p => p.IsRequired).ToList();
            return new LearningPathEnrollmentView(
                e.EnrollmentId, e.SubjectId, names.GetValueOrDefault(e.SubjectId),
                e.Status, e.EnrolledAt, e.CompletedAt, required.Count, required.Count(p => p.IsComplete), e.LevelIndex, e.HoursMinutes);
        })];
    }

    public async Task RaiseLevelAsync(PlanOwner owner, Guid enrollmentId, int toLevelIndex, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RaiseEnrollmentLevelHandler>()
            .HandleAsync(new RaiseEnrollmentLevelCommand(owner, new EnrollmentId(enrollmentId), toLevelIndex), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetStudentCountsAsync(PlanOwner owner, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetStudentCountsForOwnerQueryHandler>()
            .HandleAsync(new GetStudentCountsForOwnerQuery(owner), cancellationToken).ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> SetDisciplinesAsync(
        PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SetPlanDisciplinesHandler>()
            .HandleAsync(new SetPlanDisciplinesCommand(owner, new LearningPathId(pathId), disciplineKey, secondDisciplineKey), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> ChangeFormAsync(PlanOwner owner, Guid pathId, PathFormSpec form, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ChangeLearningPathFormHandler>()
            .HandleAsync(new ChangeLearningPathFormCommand(owner, new LearningPathId(pathId), form), cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<LearningPathDetailDto> AddStepAsync(
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
        CancellationToken cancellationToken)
        => AddStepAsync(owner, pathId, title, contentPageId, isRequired, disciplineKey: null, cancellationToken);

    public async Task<LearningPathDetailDto> AddStepAsync(
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired, string? disciplineKey,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // DEC-146 rule 3 — the lesson must be the plan owner's own page, not merely one the picker offered.
        if (contentPageId is { } pageId
            && !await scope.ServiceProvider.GetRequiredService<ILearningPathStepContent>()
                   .IsInScopeAsync(owner, pageId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.LearningPath.StepContentOutOfScope);

        return await scope.ServiceProvider.GetRequiredService<AddStepHandler>()
            .HandleAsync(
                new AddStepCommand(owner, new LearningPathId(pathId), title, contentPageId, isRequired, disciplineKey),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> SetStepDisciplineAsync(
        PlanOwner owner, Guid pathId, Guid stepId, string? disciplineKey, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SetStepDisciplineHandler>()
            .HandleAsync(new SetStepDisciplineCommand(owner, new LearningPathId(pathId), new StepId(stepId), disciplineKey), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> SetStepSeriesAsync(
        PlanOwner owner, Guid pathId, Guid stepId, Guid? seriesId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SetStepSeriesHandler>()
            .HandleAsync(new SetStepSeriesCommand(owner, new LearningPathId(pathId), new StepId(stepId), seriesId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> RemoveStepAsync(
        PlanOwner owner, Guid pathId, Guid stepId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<RemoveStepHandler>()
            .HandleAsync(new RemoveStepCommand(owner, new LearningPathId(pathId), new StepId(stepId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> ReorderStepsAsync(
        PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReorderStepsHandler>()
            .HandleAsync(new ReorderStepsCommand(owner, new LearningPathId(pathId), orderedStepIds), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> PublishAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PublishLearningPathHandler>()
            .HandleAsync(new PublishLearningPathCommand(owner, new LearningPathId(pathId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> UnpublishAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UnpublishLearningPathHandler>()
            .HandleAsync(new UnpublishLearningPathCommand(owner, new LearningPathId(pathId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LearningPathDetailDto> ArchiveAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ArchiveLearningPathHandler>()
            .HandleAsync(new ArchiveLearningPathCommand(owner, new LearningPathId(pathId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(
        PlanOwner owner, Guid learningPathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetLearningPathStepsQueryHandler>();
        return await handler.HandleAsync(
            new GetLearningPathStepsQuery(owner, new LearningPathId(learningPathId)), cancellationToken).ConfigureAwait(false);
    }
}
