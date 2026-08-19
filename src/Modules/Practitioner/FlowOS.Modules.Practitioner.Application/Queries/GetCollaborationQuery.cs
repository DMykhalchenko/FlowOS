// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetCollaborationQuery(CollaborationId Id);

public sealed class GetCollaborationHandler
{
    private readonly IStudioCollaborationRepository _repository;

    public GetCollaborationHandler(IStudioCollaborationRepository repository)
        => _repository = repository;

    public async Task<CollaborationDto?> HandleAsync(
        GetCollaborationQuery query,
        CancellationToken cancellationToken)
    {
        var collaboration = await _repository.FindAsync(query.Id, cancellationToken)
            .ConfigureAwait(false);

        return collaboration is null ? null : CollaborationDto.From(collaboration);
    }
}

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
