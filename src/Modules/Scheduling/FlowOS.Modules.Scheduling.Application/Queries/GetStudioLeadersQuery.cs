// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #7443 / DEC-258 D23-L1 — the leaders list of the space: the roster (archived rows are not on it) with what each still leads. An entry with a LinkedActorId is a teacher,
// without one an instructor; the pending invitation of an instructor is Practitioner's fact and is joined by the Web client.
public sealed record GetStudioLeadersQuery(TenantId TenantId);

public sealed record StudioLeaderDto(
    Guid Id,
    string DisplayName,
    Guid? LinkedActorId,
    string? AvatarUrl,
    string? Phone,
    bool ShowOnPublicPage,
    int FutureClasses,
    IReadOnlyList<string> Disciplines)
{
    public bool IsTeacher => LinkedActorId.HasValue;

    /// <summary>The space's owner (DEC-257), filled by the host: ownership is Platform's to answer.</summary>
    public bool IsOwner { get; init; }
}

public sealed class GetStudioLeadersHandler
{
    private readonly IStudioInstructorRepository _instructors;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _clock;

    public GetStudioLeadersHandler(IStudioInstructorRepository instructors, IScheduleSlotRepository slots, TimeProvider clock)
    {
        _instructors = instructors;
        _slots = slots;
        _clock = clock;
    }

    public async Task<IReadOnlyList<StudioLeaderDto>> HandleAsync(GetStudioLeadersQuery query, CancellationToken cancellationToken)
    {
        var roster = await _instructors.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var led = await _slots.GetFutureLedSummaryAsync(query.TenantId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var byInstructor = led.ToDictionary(l => l.InstructorId);

        return roster
            .Select(i =>
            {
                byInstructor.TryGetValue(i.Id, out var summary);
                return new StudioLeaderDto(
                    i.Id.Value, i.DisplayName, i.LinkedActorId?.Value, i.AvatarUrl, i.Phone, i.ShowOnPublicPage,
                    summary?.FutureClasses ?? 0, summary?.Disciplines ?? []);
            })
            .ToList();
    }
}
