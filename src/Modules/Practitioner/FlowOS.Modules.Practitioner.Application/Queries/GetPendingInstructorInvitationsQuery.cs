// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #7443 / DEC-258 D23-L1 — which instructors of the space have an invitation waiting; the leaders list shows them as «запрошення надіслано · чекає».
public sealed record GetPendingInstructorInvitationsQuery(TenantId TenantId);

public sealed class GetPendingInstructorInvitationsHandler
{
    private readonly IInstructorInvitationRepository _repository;
    private readonly TimeProvider _clock;

    public GetPendingInstructorInvitationsHandler(IInstructorInvitationRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public Task<IReadOnlyList<Guid>> HandleAsync(GetPendingInstructorInvitationsQuery query, CancellationToken cancellationToken)
        => _repository.GetPendingTargetsAsync(query.TenantId, _clock.GetUtcNow(), cancellationToken);
}
