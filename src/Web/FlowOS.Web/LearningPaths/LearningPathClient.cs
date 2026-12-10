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

// A row of LearningPathDetail's progress section (component-canon §6b, docs/ui/components/LearningPathDetail/spec.md):
// one enrolled client, named, with the REQUIRED-steps fraction — the same gate Enrollment.MarkStepComplete
// itself uses to decide completion, so the studio's read and the domain's own "is this done" question
// never disagree. LearningPaths owns a ClientId and never a name — CRM owns names — composed here in the
// Web layer, the same seam MembershipAdminClient.GetInWindowAsync already uses (#1904).
public sealed record LearningPathEnrollmentView(
    Guid EnrollmentId,
    Guid ClientId,
    string? ClientDisplayName,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int RequiredTotal,
    int RequiredComplete,
    int? LevelIndex = null,
    int HoursMinutes = 0);

public interface ILearningPathClient
{
    Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken cancellationToken);

    Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);

    // #6270 — the owner-scoped generalization GetTenantPathsAsync's own implementation already wraps
    // (GetOwnedLearningPathsQuery has taken a PlanOwner since #6304). Added rather than widening
    // GetTenantPathsAsync's own signature, which existing Host-only callers (the admin plans list) keep
    // using unchanged. PlatformLearningPathsFeedSource is this method's first caller — the Teacher-facet
    // twin of ContentPagesFeedSource/PlatformContentPagesFeedSource's own split (#5013).
    Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
        PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);

    // LearningPathDetail's progress section — everyone enrolled in ONE path, named, with each one's
    // required-steps fraction. Not paged: the same "a studio's own enrollment set is small" assumption
    // the cell itself makes of the tenant's path set (page-canon §6, this task's own DoD).
    Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
        TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken);

    // The editor's own surface (#5244) — CreateLearningPathPage.razor. Every write returns the full
    // LearningPathDetailDto (steps included) so the page re-renders from one consistent shape after any
    // action, exactly like GetAsync's own return. This client is the ONLY write path to the aggregate —
    // LearningPathAdminEndpoints.cs (an HTTP surface with no caller) was retired alongside it, per
    // docs/ui/pages/admin/learning-paths/spec.md's Discrepancies. Addressed by the plan's OWNER (DEC-146 (item 5 is DEC-154's),
    // #6305): the studio route passes PlanOwner.Studio(tenant), the teacher route PlanOwner.Practitioner(actor).
    Task<LearningPathDetailDto?> GetAsync(PlanOwner owner, Guid id, CancellationToken cancellationToken);
    Task<LearningPathDetailDto> CreateAsync(PlanOwner owner, string slug, string title, CancellationToken cancellationToken);

    // D52-J1/J2/J5 (#12528) — the new-plan sheet: the form is chosen at creation, and a plan «for one student» names its audience. The overload above is the
    // old editor's, which makes a Steps plan for everyone.
    Task<LearningPathDetailDto> CreateAsync(
        PlanOwner owner, string slug, string title, PathFormSpec form, EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken);

    // D52-J1 — the plan's discipline and an optional second one; refused once the first student is enrolled.
    Task<LearningPathDetailDto> SetDisciplinesAsync(
        PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken);

    // D52-J5 — «для Ольги К.»: the name of the one student a personal plan is for, by the audience id. A studio plan's audience is a CRM client, a teacher's is a person; an id
    // nobody can name is left out and the row says no name rather than a guess. Default: no names (the fakes of the other sheets do not need them).
    Task<IReadOnlyDictionary<Guid, string>> GetAudienceNamesAsync(PlanOwner owner, IReadOnlyCollection<EnrollmentSubject> audiences, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());

    // D52-J2 — the plan sheet's «Учні · N»: everyone on ONE plan of this owner, named, with the required steps each has done. The studio's CRM clients or the teacher's
    // people, by the owner's kind; an id nobody can name has no name rather than a guess. Default: nobody (the fakes of the other sheets do not need it).
    Task<IReadOnlyList<LearningPathEnrollmentView>> GetPlanStudentsAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);

    // D52-J3 (board LearningPlanLevels, #12528): the teacher raises one student's level from the student's row, to a higher level of the plan (zero-based).
    Task RaiseLevelAsync(PlanOwner owner, Guid enrollmentId, int toLevelIndex, CancellationToken cancellationToken) => Task.CompletedTask;

    // D52-J — «8 учнів» on a list row: students per plan of the owner, by plan id, in one read. A plan nobody is on has no entry.
    Task<IReadOnlyDictionary<Guid, int>> GetStudentCountsAsync(PlanOwner owner, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());

    // D52-J2 — the progress form; refused once the first student is enrolled (the sheet shows «не змінити — уже є учні» instead of a key).
    Task<LearningPathDetailDto> ChangeFormAsync(PlanOwner owner, Guid pathId, PathFormSpec form, CancellationToken cancellationToken);
    Task<LearningPathDetailDto> AddStepAsync(
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired,
        CancellationToken cancellationToken);

    // D20-L3 (#7392, boards LearningPlanEdit / LearningPlanStep): a step that closes by an attended class names its discipline. A default
    // implementation keeps every other implementer working: without a discipline it is the plain AddStepAsync above.
    Task<LearningPathDetailDto> AddStepAsync(
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, string? disciplineKey,
        CancellationToken cancellationToken)
        => disciplineKey is null
            ? AddStepAsync(owner, pathId, title, contentPageId, classTypeId, isRequired, cancellationToken)
            : throw new NotSupportedException("learning_path.step_discipline_unsupported");

    // D20-L3 (#7392): change the discipline of a step that already exists (null — closed by hand). Only the editor's save of a changed step reaches it.
    Task<LearningPathDetailDto> SetStepDisciplineAsync(PlanOwner owner, Guid pathId, Guid stepId, string? disciplineKey, CancellationToken cancellationToken)
        => throw new NotSupportedException("learning_path.step_discipline_unsupported");

    // D52-J4 (board LearningPlanStepSeries): bind a step to the owner's recurring series, or unbind it with null.
    Task<LearningPathDetailDto> SetStepSeriesAsync(PlanOwner owner, Guid pathId, Guid stepId, Guid? seriesId, CancellationToken cancellationToken)
        => throw new NotSupportedException("learning_path.step_series_unsupported");

    Task<LearningPathDetailDto> RemoveStepAsync(PlanOwner owner, Guid pathId, Guid stepId, CancellationToken cancellationToken);
    Task<LearningPathDetailDto> ReorderStepsAsync(
        PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken cancellationToken);
    Task<LearningPathDetailDto> PublishAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken);
    Task<LearningPathDetailDto> UnpublishAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken);
    Task<LearningPathDetailDto> ArchiveAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken);

    // EnrollmentDetail's step list (#5246) — steps BY ID, any status, so an archived path's existing
    // enrollments keep their progress view. Null when the path itself no longer exists. Widened from
    // TenantId to PlanOwner (#6306): a teacher-plan enrollment has no tenant.
    Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(PlanOwner owner, Guid learningPathId, CancellationToken cancellationToken);
}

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
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired,
        CancellationToken cancellationToken)
        => AddStepAsync(owner, pathId, title, contentPageId, classTypeId, isRequired, disciplineKey: null, cancellationToken);

    public async Task<LearningPathDetailDto> AddStepAsync(
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, string? disciplineKey,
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
                new AddStepCommand(owner, new LearningPathId(pathId), title, contentPageId, classTypeId, isRequired, disciplineKey),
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
