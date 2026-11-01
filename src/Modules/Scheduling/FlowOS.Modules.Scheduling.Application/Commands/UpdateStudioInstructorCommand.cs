// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7436 / DEC-258 D23-L2 — the host edits the name and the phone of an instructor (a leader without an account).
public sealed record UpdateStudioInstructorCommand(TenantId TenantId, StudioInstructorId InstructorId, string DisplayName, string? Phone);

public sealed class UpdateStudioInstructorHandler
{
    private readonly IStudioInstructorRepository _repository;
    private readonly TimeProvider _clock;

    public UpdateStudioInstructorHandler(IStudioInstructorRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<StudioInstructorDto> HandleAsync(UpdateStudioInstructorCommand command, CancellationToken cancellationToken)
    {
        var instructor = await _repository.FindAsync(command.InstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        instructor.EnsureEditable();

        var normalized = command.DisplayName.Trim();
        var roster = await _repository.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (roster.Any(i => i.Id != instructor.Id && i.LinkedActorId is null && string.Equals(i.DisplayName, normalized, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("scheduling.instructor_duplicate_placeholder_name");

        instructor.UpdateDetails(command.DisplayName, command.Phone, _clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return StudioInstructorDto.From(instructor);
    }
}
