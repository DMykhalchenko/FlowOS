// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-258 D23-L2 / DEC-254 D21-N3 — «Показувати на сторінці» in the leader's sheet.
public sealed record SetStudioInstructorShowOnPublicPageCommand(TenantId TenantId, StudioInstructorId InstructorId, bool Show);

public sealed class SetStudioInstructorShowOnPublicPageHandler
{
    private readonly IStudioInstructorRepository _repository;
    private readonly TimeProvider _clock;

    public SetStudioInstructorShowOnPublicPageHandler(IStudioInstructorRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(SetStudioInstructorShowOnPublicPageCommand command, CancellationToken cancellationToken)
    {
        var instructor = await _repository.FindAsync(command.InstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        instructor.SetShowOnPublicPage(command.Show, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
