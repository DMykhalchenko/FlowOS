// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-258 D23-L4 — at the person's request the name in the history is anonymised; the instructor must already be archived.
public sealed record AnonymiseStudioInstructorCommand(TenantId TenantId, StudioInstructorId InstructorId);

public sealed class AnonymiseStudioInstructorHandler
{
    private readonly IStudioInstructorRepository _repository;
    private readonly TimeProvider _clock;

    public AnonymiseStudioInstructorHandler(IStudioInstructorRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(AnonymiseStudioInstructorCommand command, CancellationToken cancellationToken)
    {
        var instructor = await _repository.FindAsync(command.InstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        instructor.Anonymise(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
