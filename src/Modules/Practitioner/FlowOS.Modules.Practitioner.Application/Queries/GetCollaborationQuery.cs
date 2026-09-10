// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetCollaborationsByActorQuery(PlatformActorId ActorId);

public sealed class GetCollaborationsByActorHandler
{
    private readonly IStudioCollaborationRepository _repository;

    public GetCollaborationsByActorHandler(IStudioCollaborationRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<CollaborationDto>> HandleAsync(
        GetCollaborationsByActorQuery query,
        CancellationToken cancellationToken)
    {
        var collaborations = await _repository
            .GetByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        return collaborations.Select(CollaborationDto.From).ToList();
    }
}

// #2184 — an "independent" practitioner (settings gate for Платіжна система/Підписка) is one with no
// Active studio collaboration; Paused/Ended/Declined/Withdrawn/Invited all still read as independent
// (only Active denotes real studio employment).
public sealed record GetIsIndependentPractitionerQuery(PlatformActorId ActorId);

public sealed class GetIsIndependentPractitionerHandler
{
    private readonly IStudioCollaborationRepository _repository;

    public GetIsIndependentPractitionerHandler(IStudioCollaborationRepository repository)
        => _repository = repository;

    public async Task<bool> HandleAsync(
        GetIsIndependentPractitionerQuery query,
        CancellationToken cancellationToken)
    {
        var collaborations = await _repository
            .GetByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        return !collaborations.Any(c => c.Status == CollaborationStatus.Active);
    }
}

public sealed record GetCollaborationsByTenantQuery(TenantId TenantId, int Skip = 0, int Take = 20);

public sealed class GetCollaborationsByTenantHandler
{
    private readonly IStudioCollaborationRepository _repository;

    public GetCollaborationsByTenantHandler(IStudioCollaborationRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<CollaborationDto>> HandleAsync(
        GetCollaborationsByTenantQuery query,
        CancellationToken cancellationToken)
    {
        var collaborations = await _repository
            .GetByTenantAsync(query.TenantId, query.Skip, query.Take, cancellationToken)
            .ConfigureAwait(false);

        return collaborations.Select(CollaborationDto.From).ToList();
    }
}

// #5505 — the studio's live roster of collaborations (Active|Paused), for the surface that offers the
// studio its own "end this collaboration" action. Live only: an Ended or Declined row is not a person the
// studio works with, and nothing on that surface can act on one.
public sealed record GetLiveCollaborationsByTenantQuery(TenantId TenantId);

public sealed class GetLiveCollaborationsByTenantHandler
{
    private readonly IStudioCollaborationRepository _repository;

    public GetLiveCollaborationsByTenantHandler(IStudioCollaborationRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<CollaborationDto>> HandleAsync(
        GetLiveCollaborationsByTenantQuery query,
        CancellationToken cancellationToken)
    {
        var collaborations = await _repository
            .GetLiveByTenantAsync(query.TenantId, cancellationToken)
            .ConfigureAwait(false);

        return collaborations.Select(CollaborationDto.From).ToList();
    }
}

// #5544 — the collaboration REQUESTS a practitioner sent this studio, which only the studio may answer
// (DEC-129). Invited + InitiatedBy=Practitioner: an invitation the studio itself sent is the
// practitioner's to answer and does not belong on the studio's surface.
public sealed record GetPendingRequestsByTenantQuery(TenantId TenantId);

public sealed class GetPendingRequestsByTenantHandler
{
    private readonly IStudioCollaborationRepository _repository;

    public GetPendingRequestsByTenantHandler(IStudioCollaborationRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<CollaborationDto>> HandleAsync(
        GetPendingRequestsByTenantQuery query,
        CancellationToken cancellationToken)
    {
        var requests = await _repository
            .GetPendingRequestsByTenantAsync(query.TenantId, cancellationToken)
            .ConfigureAwait(false);

        return requests.Select(CollaborationDto.From).ToList();
    }
}
