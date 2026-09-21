// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.LearningPaths;

public interface IEnrollmentClient
{
    Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> WithdrawAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> MarkStepCompleteAsync(TenantId tenantId, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> GetProgressAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken);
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
        return await handler.HandleAsync(new EnrolStudentCommand(tenantId, new LearningPathId(learningPathId), clientId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> WithdrawAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WithdrawEnrollmentHandler>();
        return await handler.HandleAsync(new WithdrawEnrollmentCommand(tenantId, new EnrollmentId(enrollmentId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> MarkStepCompleteAsync(
        TenantId tenantId, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<MarkStepCompleteHandler>();
        return await handler.HandleAsync(new MarkStepCompleteCommand(tenantId, new EnrollmentId(enrollmentId), new StepId(stepId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetStudentEnrollmentsQueryHandler>();
        return await handler.HandleAsync(new GetStudentEnrollmentsQuery(tenantId, clientId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentProgressView> GetProgressAsync(TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetEnrollmentProgressQueryHandler>();
        return await handler.HandleAsync(new GetEnrollmentProgressQuery(tenantId, new EnrollmentId(enrollmentId)), cancellationToken).ConfigureAwait(false);
    }
}
