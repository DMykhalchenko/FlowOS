// SPDX-License-Identifier: Apache-2.0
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
// follows from the studio's side).
public sealed record StudentEnrollmentSummary(
    Guid TenantId,
    string TenantName,
    Guid EnrollmentId,
    Guid LearningPathId,
    string LearningPathTitle,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int RequiredTotal,
    int RequiredComplete);

public interface IEnrollmentClient
{
    Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> WithdrawAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> MarkStepCompleteAsync(TenantId tenantId, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> GetProgressAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken);

    // «Навчання» cell's own source (#5246) — every enrollment this actor holds, across every studio they
    // are a CRM client of. Actor-scoped, not tenant-scoped: mirrors StudentMembershipClient.GetActiveMembershipsAsync.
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

    public async Task<EnrollmentProgressView> WithdrawAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WithdrawEnrollmentHandler>();
        return await handler.HandleAsync(new WithdrawEnrollmentCommand(PlanOwner.Studio(tenantId), new EnrollmentId(enrollmentId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> MarkStepCompleteAsync(
        TenantId tenantId, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<MarkStepCompleteHandler>();
        return await handler.HandleAsync(new MarkStepCompleteCommand(PlanOwner.Studio(tenantId), new EnrollmentId(enrollmentId), new StepId(stepId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetStudentEnrollmentsQueryHandler>();
        return await handler.HandleAsync(new GetStudentEnrollmentsQuery(PlanOwner.Studio(tenantId), EnrollmentSubject.OfClient(clientId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> GetProgressAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetEnrollmentProgressQueryHandler>();
        return await handler.HandleAsync(new GetEnrollmentProgressQuery(PlanOwner.Studio(tenantId), new EnrollmentId(enrollmentId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // actor → CRM client rows → enrollments. The join CRM already owns: every studio this person is a
        // client of (#2659, the same read StudentMembershipClient composes). LearningPaths must not
        // reference CRM (mirrors #1904), so this stays a Web-layer composition.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0) return [];

        var clientIds = clients.Select(c => c.Id.Value).ToList();
        var enrollments = await sp.GetRequiredService<GetEnrollmentsAcrossTenantsQueryHandler>()
            .HandleAsync(new GetEnrollmentsAcrossTenantsQuery(clientIds), cancellationToken).ConfigureAwait(false);
        if (enrollments.Count == 0) return [];

        // Batch-resolve, once per DISTINCT tenant rather than once per row: the tenant's name (studio
        // eyebrow) and its (small) path set for the title, the same "a studio authors a handful of
        // curricula, not thousands" assumption LearningPathsFeedSource already makes of this read.
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var paths = sp.GetRequiredService<GetOwnedLearningPathsQueryHandler>();

        var tenantNames = new Dictionary<Guid, string>();
        var pathTitles = new Dictionary<(Guid TenantId, Guid PathId), string>();
        foreach (var tenantId in enrollments.Select(e => e.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            tenantNames[tenantId] = tenant?.Name ?? string.Empty;

            var tenantPaths = await paths.HandleAsync(
                new GetOwnedLearningPathsQuery(PlanOwner.Studio(new TenantId(tenantId)), StatusFilter: null, PageRequest.Of(1, 500)),
                cancellationToken).ConfigureAwait(false);
            foreach (var p in tenantPaths.Items)
                pathTitles[(tenantId, p.Id)] = p.Title;
        }

        return enrollments
            .Select(e => new StudentEnrollmentSummary(
                e.TenantId,
                tenantNames.GetValueOrDefault(e.TenantId, string.Empty),
                e.EnrollmentId,
                e.LearningPathId,
                pathTitles.GetValueOrDefault((e.TenantId, e.LearningPathId), string.Empty),
                e.Status, e.EnrolledAt, e.CompletedAt,
                e.RequiredTotal, e.RequiredComplete))
            .ToList();
    }
}
