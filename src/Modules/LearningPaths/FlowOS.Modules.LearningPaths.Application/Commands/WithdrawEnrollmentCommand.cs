// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record WithdrawEnrollmentCommand(TenantId TenantId, EnrollmentId EnrollmentId);

public sealed class WithdrawEnrollmentHandler
{
    private readonly IEnrollmentRepository _repository;
    public WithdrawEnrollmentHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<EnrollmentProgressView> HandleAsync(WithdrawEnrollmentCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await _repository.FindAsync(command.EnrollmentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        enrollment.Withdraw(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return EnrollmentProgressView.From(enrollment);
    }
}
