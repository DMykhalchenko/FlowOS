// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record LinkInstructorActorCommand(TenantId TenantId, StudioInstructorId InstructorId, PlatformActorId ActorId);

public sealed class LinkInstructorActorHandler
{
    private readonly IStudioInstructorRepository _repository;

    public LinkInstructorActorHandler(IStudioInstructorRepository repository)
        => _repository = repository;

    public async Task<StudioInstructorDto> HandleAsync(
        LinkInstructorActorCommand command,
        CancellationToken cancellationToken)
    {
        var instructor = await _repository.FindAsync(command.InstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        instructor.LinkActor(command.ActorId);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return StudioInstructorDto.From(instructor);
    }
}
