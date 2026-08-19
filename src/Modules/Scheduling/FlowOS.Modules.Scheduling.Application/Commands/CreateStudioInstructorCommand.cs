// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record CreateStudioInstructorCommand(TenantId TenantId, string DisplayName, string? AvatarUrl = null);

public sealed class CreateStudioInstructorHandler
{
    private readonly IStudioInstructorRepository _repository;

    public CreateStudioInstructorHandler(IStudioInstructorRepository repository)
        => _repository = repository;

    public async Task<StudioInstructorDto> HandleAsync(
        CreateStudioInstructorCommand command,
        CancellationToken cancellationToken)
    {
        var instructor = StudioInstructor.Create(command.TenantId, command.DisplayName, command.AvatarUrl);

        await _repository.AddAsync(instructor, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return StudioInstructorDto.From(instructor);
    }
}
