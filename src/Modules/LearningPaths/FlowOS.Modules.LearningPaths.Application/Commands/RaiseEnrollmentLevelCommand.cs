// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

/// <summary>D20-L1 (DEC-246): the teacher raises a student's level to <paramref name="ToLevelIndex"/> (zero-based, on the plan's ordered levels).</summary>
public sealed record RaiseEnrollmentLevelCommand(PlanOwner Owner, EnrollmentId EnrollmentId, int ToLevelIndex);

public sealed class RaiseEnrollmentLevelHandler
{
    private readonly IEnrollmentRepository _repository;
    public RaiseEnrollmentLevelHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<EnrollmentProgressView> HandleAsync(RaiseEnrollmentLevelCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await _repository.FindAsync(command.EnrollmentId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        enrollment.RaiseLevel(command.ToLevelIndex);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return EnrollmentProgressView.From(enrollment);
    }
}
