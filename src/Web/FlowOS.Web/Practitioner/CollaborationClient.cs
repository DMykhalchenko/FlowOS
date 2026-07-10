using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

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
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<CollaborationClient> _logger;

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
        ITenantRepository tenants,
        RequestNotificationHandler requestNotification,
        ILogger<CollaborationClient> logger)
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
        _requestNotification = requestNotification;
        _logger = logger;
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

    // #2325 — the first cross-module notification trigger in this codebase (direct Web-composition
    // pattern, mirrors PractitionerScheduleClient/#1904: another module's Application handler injected
    // straight into this client, no shared event bus). A practitioner is not a CRM client, so neither
    // existing dispatcher can reach them today: Telegram resolves RecipientRef via a client-id-keyed
    // ITelegramIdentityBindingRepository lookup only, and the Email dispatcher doesn't exist yet (#1967).
    // Email is used anyway (not Telegram) so the request rests honestly Pending instead of immediately
    // failing RecipientNotResolved — recording the intent now, for #1967's future dispatcher to deliver.
    // RecipientRef uses a NEW "actor:<guid>" scheme (RequestNotificationHandler's IsValidClientRef check
    // only gates the Telegram branch, so this is safe) — #1967 must resolve this prefix, not just
    // "client:<guid>". A notification failure must never break the invite itself (the invite is the
    // valuable primary action); caught and logged, not rethrown.
    public async Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken)
    {
        var collaboration = await _invite.HandleAsync(new InviteCollaborationCommand(tenantId, actorId, profileId), cancellationToken)
            .ConfigureAwait(false);

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId,
                    NotificationChannel.Email,
                    "collaboration.invited",
                    $"actor:{actorId.Value}",
                    collaboration.Id.ToString()),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to request collaboration.invited notification for collaboration {CollaborationId}; invite still succeeded.", collaboration.Id);
        }

        return collaboration;
    }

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
