// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetOpenTeacherSeekRequestsForSpaceQuery(PlatformActorId Actor, TenantId Space);

// What the host sees of its own open requests (D52-X63c, boards DemandSeekTeacher / LeadersSeek).
public sealed record TeacherSeekRequestDto(
    TeacherSeekRequestId Id,
    string Discipline,
    SeekWhen When,
    SessionFormat Format,
    TeacherSeekArrangement Arrangement,
    int? DemandCount,
    DateTimeOffset ExpiresAtUtc);

// Read by the owner and administrators of the space (the authority that reads its «Попит»); anyone else gets relationships.teacher_seek_forbidden.
public sealed class GetOpenTeacherSeekRequestsForSpaceHandler
{
    private readonly ISpaceAuthority _authority;
    private readonly ITeacherSeekRepository _requests;
    private readonly TimeProvider _clock;

    public GetOpenTeacherSeekRequestsForSpaceHandler(ISpaceAuthority authority, ITeacherSeekRepository requests, TimeProvider clock)
    {
        _authority = authority;
        _requests = requests;
        _clock = clock;
    }

    public async Task<IReadOnlyList<TeacherSeekRequestDto>> HandleAsync(GetOpenTeacherSeekRequestsForSpaceQuery query, CancellationToken cancellationToken)
    {
        if (!await _authority.IsOwnerOrAdminAsync(query.Actor, query.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekForbidden);

        var open = await _requests.GetOpenOfSpaceAsync(query.Space, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return [.. open.Select(r => new TeacherSeekRequestDto(r.Id, r.Discipline, r.When, r.Format, r.Arrangement, r.DemandCount, r.ExpiresAtUtc))];
    }
}
