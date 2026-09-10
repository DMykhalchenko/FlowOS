// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

public interface ICollaborationClient
{
    Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #4087 — the ACTIVE subset only, for a public "Where I teach" list: an Invited/Paused/Ended
    // collaboration is not a studio this practitioner currently teaches at. Not scoped to "own" viewer —
    // any practitioner's active studios are exactly what this page is public about.
    Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #2184 — gates the Платіжна система/Підписка settings categories to independent practitioners.
    Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #4456 — targetStudioInstructorId: an existing, unlinked StudioInstructor placeholder row the host
    // designates as "this invite is for them" (avoids a duplicate roster row on accept). Null (default)
    // keeps today's behaviour — no UI caller sets this yet; the picker itself is tracked separately.
    Task<CollaborationDto> InviteAsync(
        TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken,
        Guid? targetStudioInstructorId = null);
    Task<CollaborationDto> AcceptAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> DeclineAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> WithdrawAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> PauseAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<CollaborationDto> ResumeAsync(CollaborationId id, CancellationToken cancellationToken);
    // #5505 — the studio's live (Active|Paused) collaborations, for the instructor roster: which of its
    // own rows is a person it may end a collaboration with.
    Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    // #5505 — endedBy carries the CALLER's identities; the aggregate decides which party that makes them
    // and refuses a caller who is neither (studio_collaboration.not_a_party).
    Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken);
}

// Each operation resolves its handlers/repository from a fresh DI child scope instead of
// constructor-injecting them, so overlapping calls from a page and its children never share
// (and race on) the one circuit-scoped DbContext — the hazard behind #2453/#3396. See ADR-0014, #3457.
public sealed class CollaborationClient : ICollaborationClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CollaborationClient> _logger;

    public CollaborationClient(IServiceScopeFactory scopeFactory, ILogger<CollaborationClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Batch-resolves each distinct studio's name once (mirrors StudentClient.GetFeedAsync /
    // FeedSlotMapper) instead of CollaborationsPage doing its own per-render N-lookup loop (#1911).
    public async Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var getByActor = scope.ServiceProvider.GetRequiredService<GetCollaborationsByActorHandler>();
        var collaborations = await getByActor.HandleAsync(new GetCollaborationsByActorQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        if (collaborations.Count == 0) return collaborations;

        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var tenantInfo = new Dictionary<Guid, (string Name, string Slug)>();
        foreach (var tenantId in collaborations.Select(c => c.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            tenantInfo[tenantId] = (tenant?.Name ?? string.Empty, tenant?.Slug ?? string.Empty);
        }

        return collaborations
            .Select(c =>
            {
                var (name, slug) = tenantInfo.GetValueOrDefault(c.TenantId);
                return c with { TenantName = name, TenantSlug = slug };
            })
            .ToList();
    }

    // #5496 — the public page (the only caller) renders every row with no display cap of its own
    // (unlike Sessions, one collaboration is a single 44px line, and a practitioner's active-studio
    // count is structurally small); this read-side ceiling exists so an unbounded collaboration count
    // still cannot grow the page without bound. Same ceiling as GetUpcomingClassesByInstructorAsync's
    // Sessions cap, for symmetry — not a measured limit of its own.
    private const int ActiveCollaborationsCap = 20;

    public async Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var all = await GetOwnCollaborationsAsync(actorId, cancellationToken).ConfigureAwait(false);
        return all.Where(c => c.Status == nameof(CollaborationStatus.Active)).Take(ActiveCollaborationsCap).ToList();
    }

    public async Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetIsIndependentPractitionerHandler>();
        return await handler.HandleAsync(new GetIsIndependentPractitionerQuery(actorId), cancellationToken).ConfigureAwait(false);
    }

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
    public async Task<CollaborationDto> InviteAsync(
        TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken,
        Guid? targetStudioInstructorId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var invite = scope.ServiceProvider.GetRequiredService<InviteCollaborationHandler>();
        var collaboration = await invite.HandleAsync(
            new InviteCollaborationCommand(tenantId, actorId, profileId, targetStudioInstructorId), cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var requestNotification = scope.ServiceProvider.GetRequiredService<RequestNotificationHandler>();
            await requestNotification.HandleAsync(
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

    public async Task<CollaborationDto> AcceptAsync(CollaborationId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AcceptCollaborationHandler>();
        return await handler.HandleAsync(new AcceptCollaborationCommand(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> DeclineAsync(CollaborationId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeclineCollaborationHandler>();
        return await handler.HandleAsync(new DeclineCollaborationCommand(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> WithdrawAsync(CollaborationId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WithdrawCollaborationHandler>();
        return await handler.HandleAsync(new WithdrawCollaborationCommand(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> PauseAsync(CollaborationId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PauseCollaborationHandler>();
        return await handler.HandleAsync(new PauseCollaborationCommand(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> ResumeAsync(CollaborationId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResumeCollaborationHandler>();
        return await handler.HandleAsync(new ResumeCollaborationCommand(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetLiveCollaborationsByTenantHandler>();
        return await handler.HandleAsync(new GetLiveCollaborationsByTenantQuery(tenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> EndAsync(
        CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<EndCollaborationHandler>();
        return await handler.HandleAsync(new EndCollaborationCommand(id, reasonCode, endedBy), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GrantPorukaHandler>();
        return await handler.HandleAsync(new GrantPorukaCommand(id, isEmergingTalent), cancellationToken).ConfigureAwait(false);
    }
}
