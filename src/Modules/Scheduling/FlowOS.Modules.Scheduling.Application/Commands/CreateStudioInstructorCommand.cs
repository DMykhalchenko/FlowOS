// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record CreateStudioInstructorCommand(TenantId TenantId, string DisplayName, string? AvatarUrl = null, string? Phone = null);

public sealed class CreateStudioInstructorHandler
{
    private readonly IStudioInstructorRepository _repository;
    private readonly TimeProvider _clock;

    public CreateStudioInstructorHandler(IStudioInstructorRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<StudioInstructorDto> HandleAsync(
        CreateStudioInstructorCommand command,
        CancellationToken cancellationToken)
    {
        // #4733 — this form has no duplicate/idempotency check of any kind, and nothing at the DB level
        // catches it either (no unique constraint on DisplayName). A host who submits the same name twice
        // — a retry, a repeated visit not realizing the first one landed — gets a second, third, fourth
        // unlinked placeholder row with the identical name, and the roster/instructor picker (both a plain
        // Where(TenantId) with no Distinct) render every one of them. Scoped to UNLINKED-vs-UNLINKED only:
        // a row someone already claimed via LinkActor (DEC-032) is a distinct, real person, and blocking a
        // genuinely different person who happens to share a first name would have NO recovery (the
        // aggregate exposes no rename — #3336) — only the accidental-resubmission case this issue reports
        // is unambiguous enough to refuse outright.
        var normalized = command.DisplayName.Trim();
        var existing = await _repository.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing.Any(i => i.LinkedActorId is null && string.Equals(i.DisplayName, normalized, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("scheduling.instructor_duplicate_placeholder_name");

        var instructor = StudioInstructor.Create(command.TenantId, command.DisplayName, command.AvatarUrl);

        // DEC-258 D21-N2: «+ Додати інструктора» takes a name and an optional phone.
        if (!string.IsNullOrWhiteSpace(command.Phone))
            instructor.UpdateDetails(instructor.DisplayName, command.Phone, _clock.GetUtcNow());

        await _repository.AddAsync(instructor, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return StudioInstructorDto.From(instructor);
    }
}
