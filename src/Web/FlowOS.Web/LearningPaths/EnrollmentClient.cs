// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.LearningPaths;

// «Навчання»'s own row (#5246, docs/ui/components/EnrollmentDetail/spec.md) — one enrollment, cross-tenant,
// with the curriculum's title and studio name already resolved so the cell needs no per-row fetch. The
// required-steps fraction, not the raw step count — Enrollment.MarkStepComplete's own gate, so this read
// and the domain's "is this done" question never disagree (the same rule LearningPathEnrollmentView above
// follows from the studio's side). TenantId/TenantName are nullable since #6306: a teacher-plan enrolment
// (LearningPath.Owner.Kind == Practitioner) has no tenant at all (IPlatformOwned).
// PlanOwner rides along (#6306) so EnrollmentDetail can act on the row (GetProgress/MarkStepComplete/
// Withdraw) without a separate TenantId parameter — a teacher-plan row has none, and PlanOwner is the
// one fact every one of those calls actually needs (each already takes PlanOwner at the Application layer).
public sealed record StudentEnrollmentSummary(
    Guid? TenantId,
    string? TenantName,
    PlanOwner PlanOwner,
    Guid EnrollmentId,
    Guid LearningPathId,
    string LearningPathTitle,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int RequiredTotal,
    int RequiredComplete,
    // Who the plan is from — the studio's name, or the teacher's short name («Марія Б.») for a teacher plan: what tells two plans of one list apart («Меню», D52-N13). Null when a teacher has no profile name.
    string? OwnerName = null,
    // D52-X44 (#11633) — the form of the plan and what its progress is made of: a Levels plan names its current level, an Hours plan counts minutes against a goal.
    string Form = "Steps",
    string? LevelName = null,
    int? LevelIndex = null,
    int LevelCount = 0,
    int HoursMinutes = 0,
    int? HoursGoalMinutes = null,
    // #9736 — every level of a Levels plan by name, in order, so a row can draw them all and mark the current one (LevelIndex); null for the other forms.
    IReadOnlyList<string>? Levels = null);

public interface IEnrollmentClient
{
    Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken);

    // #6306 (DEC-146 (item 5 is DEC-154's) rule 4) — the teacher-plan leg: enrolling an actor into the TEACHER's own plan,
    // gated on an open TeacherStudentEdge. The gate is composed HERE, not in LearningPaths.Application —
    // that module must not reference Relationships (this feature's own AC).
    Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(
        PlatformActorId teacherId, Guid learningPathId, PlatformActorId studentId, CancellationToken cancellationToken);

    // #6306 — widened from TenantId to PlanOwner: a teacher-plan enrollment has no tenant, and the
    // student's own EnrollmentDetail sheet (the only caller of these three) needs to withdraw/complete a
    // step/read progress on EITHER kind of row. Every Application-layer command/query already took a
    // PlanOwner — only the Web client's own signature was tenant-shaped.
    Task<EnrollmentProgressView> WithdrawAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> MarkStepCompleteAsync(PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> GetProgressAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken);

    // «Навчання» cell's own source (#5246) — every enrollment this actor holds, across every studio they
    // are a CRM client of, PLUS every teacher-plan enrolment held under the actor's own PlatformActor
    // subject (#6306). Actor-scoped, not tenant-scoped.
    Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// ADR-0014: one child scope per operation — see LearningPathClient.
public sealed class EnrollmentClient : IEnrollmentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public EnrollmentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<StudentEnrollmentView> EnrolAsync(
        TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<EnrolStudentHandler>();
        return await handler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(tenantId), new LearningPathId(learningPathId), EnrollmentSubject.OfClient(clientId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(
        PlatformActorId teacherId, Guid learningPathId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // DEC-146 rule 4 — composed here so LearningPaths.Application never has to reference
        // Relationships (this feature's own AC): a teacher may enrol only an actor who holds an open
        // TeacherStudentEdge with them.
        var edges = sp.GetRequiredService<FlowOS.Web.Relationships.ITeacherStudentEdgeClient>();
        var hasOpenEdge = await edges.HasOpenChannelAsync(teacherId, studentId, cancellationToken).ConfigureAwait(false);
        if (!hasOpenEdge)
            throw new InvalidOperationException(DomainErrorCodes.Enrollment.NoOpenTeacherEdge);

        var handler = sp.GetRequiredService<EnrolStudentHandler>();
        return await handler.HandleAsync(
            new EnrolStudentCommand(
                PlanOwner.Practitioner(teacherId), new LearningPathId(learningPathId), EnrollmentSubject.OfActor(studentId)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> WithdrawAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WithdrawEnrollmentHandler>();
        return await handler.HandleAsync(new WithdrawEnrollmentCommand(owner, new EnrollmentId(enrollmentId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> MarkStepCompleteAsync(
        PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<MarkStepCompleteHandler>();
        return await handler.HandleAsync(new MarkStepCompleteCommand(owner, new EnrollmentId(enrollmentId), new StepId(stepId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetStudentEnrollmentsQueryHandler>();
        return await handler.HandleAsync(new GetStudentEnrollmentsQuery(PlanOwner.Studio(tenantId), EnrollmentSubject.OfClient(clientId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> GetProgressAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetEnrollmentProgressQueryHandler>();
        return await handler.HandleAsync(new GetEnrollmentProgressQuery(owner, new EnrollmentId(enrollmentId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // actor → CRM client rows, the join CRM already owns: every studio this person is a client of
        // (#2659). LearningPaths must not reference CRM
        // (mirrors #1904), so this stays a Web-layer composition.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);

        // #6306 — the subject UNION: one Client-kind subject per studio relationship, plus the actor's
        // own PlatformActor-kind subject for any teacher-plan enrolment. A student with no CRM client
        // anywhere can still hold a teacher-plan enrolment, so this never short-circuits on an empty
        // client list the way the pre-#6306 read did.
        var subjects = new List<EnrollmentSubject>(clients.Count + 1);
        subjects.AddRange(clients.Select(c => EnrollmentSubject.OfClient(c.Id.Value)));
        subjects.Add(EnrollmentSubject.OfActor(actorId));

        var enrollments = await sp.GetRequiredService<GetEnrollmentsForSubjectsQueryHandler>()
            .HandleAsync(new GetEnrollmentsForSubjectsQuery(subjects), cancellationToken).ConfigureAwait(false);
        if (enrollments.Count == 0) return [];

        // Batch-resolve, once per DISTINCT plan owner rather than once per row: the tenant's name (studio
        // eyebrow, studio-plan rows only) and each owner's (small) path set for the title, the same
        // "a studio/teacher authors a handful of curricula, not thousands" assumption LearningPathsFeedSource
        // already makes of the studio side.
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var paths = sp.GetRequiredService<GetOwnedLearningPathsQueryHandler>();

        var tenantNames = new Dictionary<Guid, string>();
        var teacherNames = new Dictionary<Guid, string?>();
        var profiles = sp.GetRequiredService<FlowOS.Modules.Practitioner.Application.Queries.IPractitionerProfileRepository>();
        var pathTitles = new Dictionary<(PlanOwner Owner, Guid PathId), string>();
        var pathForms = new Dictionary<(PlanOwner Owner, Guid PathId), FlowOS.Modules.LearningPaths.Application.Queries.LearningPathListItemDto>();
        foreach (var owner in enrollments.Select(e => e.PlanOwner).Distinct())
        {
            if (owner.TenantId is { } tenantId)
            {
                var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
                tenantNames[tenantId.Value] = tenant?.Name ?? string.Empty;
            }
            else if (owner.Kind == PlanOwnerKind.Practitioner)
            {
                var profile = await profiles.FindByActorAsync(new PlatformActorId(owner.Id), cancellationToken).ConfigureAwait(false);
                teacherNames[owner.Id] = FlowOS.Web.Leasing.SpaceHallsClient.ShortNameOf(profile?.DisplayName);
            }

            var ownerPaths = await paths.HandleAsync(
                new GetOwnedLearningPathsQuery(owner, StatusFilter: null, PageRequest.Of(1, 500)),
                cancellationToken).ConfigureAwait(false);
            foreach (var p in ownerPaths.Items)
            {
                pathTitles[(owner, p.Id)] = p.Title;
                pathForms[(owner, p.Id)] = p;
            }
        }

        return enrollments
            .Select(e => new StudentEnrollmentSummary(
                e.TenantId,
                e.TenantId is { } tenantId ? tenantNames.GetValueOrDefault(tenantId, string.Empty) : null,
                e.PlanOwner,
                e.EnrollmentId,
                e.LearningPathId,
                pathTitles.GetValueOrDefault((e.PlanOwner, e.LearningPathId), string.Empty),
                e.Status, e.EnrolledAt, e.CompletedAt,
                e.RequiredTotal, e.RequiredComplete,
                e.TenantId is { } studio ? tenantNames.GetValueOrDefault(studio) : teacherNames.GetValueOrDefault(e.PlanOwner.Id),
                e.Form,
                LevelNameOf(pathForms.GetValueOrDefault((e.PlanOwner, e.LearningPathId)), e.LevelIndex),
                e.LevelIndex, e.LevelCount, e.HoursMinutes,
                pathForms.GetValueOrDefault((e.PlanOwner, e.LearningPathId))?.HoursGoalMinutes,
                e.Form == nameof(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Levels) ? pathForms.GetValueOrDefault((e.PlanOwner, e.LearningPathId))?.Levels : null))
            .ToList();
    }

    private static string? LevelNameOf(FlowOS.Modules.LearningPaths.Application.Queries.LearningPathListItemDto? path, int? levelIndex) =>
        path?.Levels is { } levels && levelIndex is { } index && index >= 0 && index < levels.Count ? levels[index] : null;
}
