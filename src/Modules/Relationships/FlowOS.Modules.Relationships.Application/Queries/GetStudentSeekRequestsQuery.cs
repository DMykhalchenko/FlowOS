// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Queries;

// «Мої запити» (MySeekRequests, D52-X63, #12147): the student's own «Шукаю» requests — to one teacher or to «усім», no date — newest first.
// A request they cancelled is gone from the list; one sent from the dated sheet (D52-X29) stays in its own list, not here.
public sealed record GetStudentSeekRequestsQuery(PlatformActorId StudentId);

public sealed class GetStudentSeekRequestsHandler
{
    private readonly ISessionInterestRequestRepository _requests;

    public GetStudentSeekRequestsHandler(ISessionInterestRequestRepository requests) => _requests = requests;

    public Task<IReadOnlyList<SessionInterestRequest>> HandleAsync(GetStudentSeekRequestsQuery query, CancellationToken cancellationToken) =>
        _requests.GetSeekOfStudentAsync(query.StudentId, cancellationToken);
}
