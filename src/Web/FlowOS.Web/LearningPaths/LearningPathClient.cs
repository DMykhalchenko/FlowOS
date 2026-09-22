// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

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
    int RequiredComplete);

public interface ILearningPathClient
{
    Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken cancellationToken);

    Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);

    // LearningPathDetail's progress section — everyone enrolled in ONE path, named, with each one's
    // required-steps fraction. Not paged: the same "a studio's own enrollment set is small" assumption
    // the cell itself makes of the tenant's path set (page-canon §6, this task's own DoD).
    Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
        TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken);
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
        return await handler.HandleAsync(new GetPublishedLearningPathQuery(tenantId, slug), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantLearningPathsQueryHandler>();
        return await handler.HandleAsync(new GetTenantLearningPathsQuery(tenantId, statusFilter, page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
        TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var enrollments = await scope.ServiceProvider
            .GetRequiredService<GetEnrollmentsForLearningPathQueryHandler>()
            .HandleAsync(new GetEnrollmentsForLearningPathQuery(tenantId, new LearningPathId(learningPathId)), cancellationToken)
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
}
