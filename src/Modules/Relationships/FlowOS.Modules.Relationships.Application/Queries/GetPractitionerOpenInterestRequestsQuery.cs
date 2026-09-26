// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #6232 — the practitioner's inbox: Open requests addressed to them, soonest window first.
public sealed record GetPractitionerOpenInterestRequestsQuery(PlatformActorId PractitionerId);

public sealed class GetPractitionerOpenInterestRequestsHandler
{
    private readonly ISessionInterestRequestRepository _requests;

    public GetPractitionerOpenInterestRequestsHandler(ISessionInterestRequestRepository requests) => _requests = requests;

    public async Task<IReadOnlyList<SessionInterestRequestDto>> HandleAsync(
        GetPractitionerOpenInterestRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = await _requests.GetOpenForPractitionerAsync(query.PractitionerId, cancellationToken).ConfigureAwait(false);
        return [.. requests.Select(SessionInterestRequestDto.From)];
    }
}
