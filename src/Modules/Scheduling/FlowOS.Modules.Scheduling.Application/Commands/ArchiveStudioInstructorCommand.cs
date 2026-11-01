// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record ArchiveStudioInstructorCommand(TenantId TenantId, StudioInstructorId InstructorId);

// The error names the count (DEC-258 D23-L4): the sheet reads «Замінити на N заняттях» from it, then archives again once ReplaceLeader has handed the classes over.
public sealed class InstructorHasFutureClassesException : InvalidOperationException
{
    public const string MessageKey = "scheduling.instructor_archive_has_future_classes";

    public InstructorHasFutureClassesException() : base(MessageKey) { }

    public InstructorHasFutureClassesException(string message) : base(message) { }

    public InstructorHasFutureClassesException(string message, Exception innerException) : base(message, innerException) { }

    public InstructorHasFutureClassesException(int count) : base(MessageKey) => Count = count;

    public int Count { get; }
}

public sealed class ArchiveStudioInstructorHandler
{
    private readonly IStudioInstructorRepository _repository;
    private readonly IScheduleSlotRepository _slotRepository;
    private readonly TimeProvider _clock;

    public ArchiveStudioInstructorHandler(IStudioInstructorRepository repository, IScheduleSlotRepository slotRepository, TimeProvider clock)
    {
        _repository = repository;
        _slotRepository = slotRepository;
        _clock = clock;
    }

    // Check-then-act like DeleteStudioInstructorHandler (#4750): a class assigned between the count and the save is the same accepted, narrow race.
    public async Task HandleAsync(ArchiveStudioInstructorCommand command, CancellationToken cancellationToken)
    {
        var instructor = await _repository.FindAsync(command.InstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        var future = await _slotRepository.CountFutureForInstructorAsync(command.TenantId, command.InstructorId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (future > 0)
            throw new InstructorHasFutureClassesException(future);

        instructor.Archive(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
