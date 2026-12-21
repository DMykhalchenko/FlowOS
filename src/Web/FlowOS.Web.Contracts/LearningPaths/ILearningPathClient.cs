// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.LearningPaths;

// A row of the plan sheet's «Учні» section (board LearningPlanDetail, #12528):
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

    // The plan sheet's «Учні» section — everyone enrolled in ONE path, named, with each one's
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
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
        CancellationToken cancellationToken);

    // D20-L3 (#7392, boards LearningPlanEdit / LearningPlanStep): a step that closes by an attended class names its discipline. A default
    // implementation keeps every other implementer working: without a discipline it is the plain AddStepAsync above.
    Task<LearningPathDetailDto> AddStepAsync(
        PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired, string? disciplineKey,
        CancellationToken cancellationToken)
        => disciplineKey is null
            ? AddStepAsync(owner, pathId, title, contentPageId, isRequired, cancellationToken)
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
