using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

public interface ICollaborationClient
{
    Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #2184 — gates the Платіжна система/Підписка settings categories to independent practitioners.
    Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken);
    Task<CollaborationDto> AcceptAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> DeclineAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> WithdrawAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> PauseAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> ResumeAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CancellationToken cancellationToken);
    Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken);
}

public sealed class CollaborationClient : ICollaborationClient
{
    private readonly GetCollaborationsByActorHandler _getByActor;
    private readonly GetIsIndependentPractitionerHandler _isIndependent;
    private readonly InviteCollaborationHandler _invite;
    private readonly AcceptCollaborationHandler _accept;
    private readonly DeclineCollaborationHandler _decline;
    private readonly WithdrawCollaborationHandler _withdraw;
    private readonly PauseCollaborationHandler _pause;
    private readonly ResumeCollaborationHandler _resume;
    private readonly EndCollaborationHandler _end;
    private readonly GrantPorukaHandler _grantPoruka;
    private readonly ITenantRepository _tenants;

    public CollaborationClient(
        GetCollaborationsByActorHandler getByActor,
        GetIsIndependentPractitionerHandler isIndependent,
        InviteCollaborationHandler invite,
        AcceptCollaborationHandler accept,
        DeclineCollaborationHandler decline,
        WithdrawCollaborationHandler withdraw,
        PauseCollaborationHandler pause,
        ResumeCollaborationHandler resume,
        EndCollaborationHandler end,
        GrantPorukaHandler grantPoruka,
        ITenantRepository tenants)
    {
        _getByActor = getByActor;
        _isIndependent = isIndependent;
        _invite = invite;
        _accept = accept;
        _decline = decline;
        _withdraw = withdraw;
        _pause = pause;
        _resume = resume;
        _end = end;
        _grantPoruka = grantPoruka;
        _tenants = tenants;
    }

    // Batch-resolves each distinct studio's name once (mirrors StudentClient.GetFeedAsync /
    // FeedSlotMapper) instead of CollaborationsPage doing its own per-render N-lookup loop (#1911).
    public async Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var collaborations = await _getByActor.HandleAsync(new GetCollaborationsByActorQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        if (collaborations.Count == 0) return collaborations;

        var tenantNames = new Dictionary<Guid, string>();
        foreach (var tenantId in collaborations.Select(c => c.TenantId).Distinct())
        {
            var tenant = await _tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            tenantNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        return collaborations
            .Select(c => c with { TenantName = tenantNames.GetValueOrDefault(c.TenantId, string.Empty) })
            .ToList();
    }

    public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _isIndependent.HandleAsync(new GetIsIndependentPractitionerQuery(actorId), cancellationToken);

    public Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken)
        => _invite.HandleAsync(new InviteCollaborationCommand(tenantId, actorId, profileId), cancellationToken);

    public Task<CollaborationDto> AcceptAsync(CollaborationId id, CancellationToken cancellationToken)
        => _accept.HandleAsync(new AcceptCollaborationCommand(id), cancellationToken);

    public Task<CollaborationDto> DeclineAsync(CollaborationId id, CancellationToken cancellationToken)
        => _decline.HandleAsync(new DeclineCollaborationCommand(id), cancellationToken);

    public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CancellationToken cancellationToken)
        => _withdraw.HandleAsync(new WithdrawCollaborationCommand(id), cancellationToken);

    public Task<CollaborationDto> PauseAsync(CollaborationId id, CancellationToken cancellationToken)
        => _pause.HandleAsync(new PauseCollaborationCommand(id), cancellationToken);

    public Task<CollaborationDto> ResumeAsync(CollaborationId id, CancellationToken cancellationToken)
        => _resume.HandleAsync(new ResumeCollaborationCommand(id), cancellationToken);

    public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CancellationToken cancellationToken)
        => _end.HandleAsync(new EndCollaborationCommand(id, reasonCode), cancellationToken);

    public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken)
        => _grantPoruka.HandleAsync(new GrantPorukaCommand(id, isEmergingTalent), cancellationToken);
}
