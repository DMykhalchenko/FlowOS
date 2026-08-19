// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetStudentProfileQuery(PlatformActorId ActorId);

public sealed class GetStudentProfileHandler
{
    private readonly IStudentProfileRepository _repository;

    public GetStudentProfileHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto?> HandleAsync(
        GetStudentProfileQuery query,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return profile is null ? null : StudentProfileDto.From(profile);
    }
}
