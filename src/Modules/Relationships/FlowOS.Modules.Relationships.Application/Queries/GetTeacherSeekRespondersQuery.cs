// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetTeacherSeekRespondersQuery(PlatformActorId Actor, TenantId Space, TeacherSeekRequestId Request);

// «Відгукнулись · N» of «Ведучі» (D52-X63c): who answered one open request of the space, oldest first. Only the space's owner and administrators read it; a request of another space answers with nobody.
public sealed class GetTeacherSeekRespondersHandler
{
    private readonly ISpaceAuthority _authority;
    private readonly ITeacherSeekRepository _requests;

    public GetTeacherSeekRespondersHandler(ISpaceAuthority authority, ITeacherSeekRepository requests)
    {
        _authority = authority;
        _requests = requests;
    }

    public async Task<IReadOnlyList<PlatformActorId>> HandleAsync(GetTeacherSeekRespondersQuery query, CancellationToken cancellationToken)
    {
        if (!await _authority.IsOwnerOrAdminAsync(query.Actor, query.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekForbidden);

        return await _requests.GetRespondersAsync(query.Space, query.Request, cancellationToken).ConfigureAwait(false);
    }
}
