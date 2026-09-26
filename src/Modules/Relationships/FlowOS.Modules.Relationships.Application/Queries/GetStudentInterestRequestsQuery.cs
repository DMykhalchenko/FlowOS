// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #6232 — the student's own requests, every status, newest first: a resolved request is still an answer
// the student is waiting to read.
public sealed record GetStudentInterestRequestsQuery(PlatformActorId StudentId);

public sealed class GetStudentInterestRequestsHandler
{
    private readonly ISessionInterestRequestRepository _requests;

    public GetStudentInterestRequestsHandler(ISessionInterestRequestRepository requests) => _requests = requests;

    public async Task<IReadOnlyList<SessionInterestRequestDto>> HandleAsync(
        GetStudentInterestRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = await _requests.GetForStudentAsync(query.StudentId, cancellationToken).ConfigureAwait(false);
        return [.. requests.Select(SessionInterestRequestDto.From)];
    }
}
