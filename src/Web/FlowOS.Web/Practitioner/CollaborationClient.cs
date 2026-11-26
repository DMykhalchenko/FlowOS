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
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using FlowOS.Web.People;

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
    // #5544 — invitedBy is the CALLER's own identities, and the direction of the invite is derived from
    // it: a host inviting a practitioner, or (since #4785) a practitioner asking a studio for space.
    Task<CollaborationDto> InviteAsync(
        TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy,
        CancellationToken cancellationToken, Guid? targetStudioInstructorId = null);
    // #5544 — each transition carries the caller's identities for the same reason EndAsync does: the
    // aggregate decides which party they are, and whether this transition is theirs to take.
    Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken);
    Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken);
    // #5505 — the studio's live (Active|Paused) collaborations, for the instructor roster: which of its
    // own rows is a person it may end a collaboration with.
    Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    // #5544 — the requests practitioners sent THIS studio, which only the studio may answer (DEC-129),
    // each carrying the requester's display name so the row names a person rather than a guid.
    Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    // #5505 — endedBy carries the CALLER's identities; the aggregate decides which party that makes them
    // and refuses a caller who is neither (studio_collaboration.not_a_party).
    Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> GrantPorukaAsync(
        CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken);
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
        var settings = scope.ServiceProvider.GetRequiredService<IStudioSettingsClient>();
        var tenantInfo = new Dictionary<Guid, (string Name, string Slug, string? LogoRef, IReadOnlyList<string> Disciplines)>();
        foreach (var tenantId in collaborations.Select(c => c.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            var disciplines = await settings.GetDisciplinesWelcomedAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            tenantInfo[tenantId] = (tenant?.Name ?? string.Empty, tenant?.Slug ?? string.Empty, tenant?.LogoRef, disciplines);
        }

        // #11449 — by the studio's name, the way the page and the public profile read them. The repository returns them in no order, and
        // «Де викладаю» keeps the first 20 of this list, so which twenty studios a person sees was the database's choice.
        return collaborations
            .Select(c =>
            {
                var (name, slug, logoRef, disciplines) = tenantInfo.GetValueOrDefault(c.TenantId);
                return c with { TenantName = name, TenantSlug = slug, TenantLogoRef = logoRef, TenantDisciplines = disciplines };
            })
            .ByName(c => c.TenantName, c => c.TenantId, c => c.Id)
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
        TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy,
        CancellationToken cancellationToken, Guid? targetStudioInstructorId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var invite = scope.ServiceProvider.GetRequiredService<InviteCollaborationHandler>();
        var collaboration = await invite.HandleAsync(
            new InviteCollaborationCommand(tenantId, actorId, profileId, invitedBy, targetStudioInstructorId), cancellationToken)
            .ConfigureAwait(false);

        // #5544 — «collaboration.invited» is addressed `actor:<the practitioner>` and says "a studio
        // invited you". When the PRACTITIONER is the sender (#4785's find-space request) that notice
        // goes to the person who just pressed the button, about their own act — so it is not sent.
        // The studio, which since DEC-129 is the only side that may answer, gets NO notification here:
        // a studio-addressed RecipientRef scheme does not exist (the Notifications module knows
        // `actor:` and `client:` only), and inventing one is that module's call, not this client's.
        // The studio does see the request — it is rendered on its own instructor roster — so nobody is
        // stranded; what is missing is the push, which belongs with #1967's dispatcher.
        if (invitedBy.ActorId is not null && invitedBy.ActorId == actorId)
            return collaboration;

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

    public async Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AcceptCollaborationHandler>();
        return await handler.HandleAsync(new AcceptCollaborationCommand(id, acceptedBy), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeclineCollaborationHandler>();
        return await handler.HandleAsync(new DeclineCollaborationCommand(id, declinedBy), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WithdrawCollaborationHandler>();
        return await handler.HandleAsync(new WithdrawCollaborationCommand(id, withdrawnBy), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PauseCollaborationHandler>();
        return await handler.HandleAsync(new PauseCollaborationCommand(id, pausedBy), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResumeCollaborationHandler>();
        return await handler.HandleAsync(new ResumeCollaborationCommand(id, resumedBy), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetLiveCollaborationsByTenantHandler>();
        return await handler.HandleAsync(new GetLiveCollaborationsByTenantQuery(tenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(
        TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPendingRequestsByTenantHandler>();
        var requests = await handler.HandleAsync(new GetPendingRequestsByTenantQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);

        if (requests.Count == 0) return requests;

        // One lookup per distinct requester, mirroring GetOwnCollaborationsAsync's tenant-name join
        // (#1911) rather than letting the page do a per-render loop. A profile that cannot be resolved
        // leaves the name null and the page falls back to a neutral label: a request whose profile read
        // failed must still be answerable, since refusing to render it is refusing to answer it.
        var profiles = scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>();
        var names = new Dictionary<Guid, string?>();
        foreach (var actorId in requests.Select(r => r.PractitionerActorId).Distinct())
        {
            var profile = await profiles
                .HandleAsync(new GetOwnPractitionerProfileQuery(new PlatformActorId(actorId)), cancellationToken)
                .ConfigureAwait(false);
            names[actorId] = profile?.DisplayName;
        }

        return requests.Select(r => r with { PractitionerName = names.GetValueOrDefault(r.PractitionerActorId) }).ToList();
    }

    public async Task<CollaborationDto> EndAsync(
        CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // #7438 — the future classes of the teacher are Scheduling's; Practitioner cannot see them, and the Web layer is where the two modules meet (ADR-0015).
        var futureClasses = await CountFutureClassesAsync(scope.ServiceProvider, id, endedBy, cancellationToken).ConfigureAwait(false);
        if (futureClasses > 0)
            throw new CollaborationEndHasFutureClassesException(futureClasses);

        var handler = scope.ServiceProvider.GetRequiredService<EndCollaborationHandler>();
        return await handler.HandleAsync(new EndCollaborationCommand(id, reasonCode, endedBy), cancellationToken).ConfigureAwait(false);
    }

    // The classes that have not started and are led by the collaborating teacher in this space: through the roster row linked to their actor and, for a
    // collaboration not yet accepted, the row the invitation targets. An unknown collaboration counts none — the handler answers not_found.
    private static async Task<int> CountFutureClassesAsync(IServiceProvider services, CollaborationId id, CollaborationParty endedBy, CancellationToken cancellationToken)
    {
        var collaboration = await services.GetRequiredService<IStudioCollaborationRepository>().FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (collaboration is null)
            return 0;

        // The caller must be a party BEFORE anything about the space's schedule is read or answered: the number is the studio's own data.
        collaboration.RequireParty(endedBy);

        var roster = services.GetRequiredService<IStudioInstructorRepository>();
        var instructorIds = (await roster.GetByLinkedActorIdsAsync([collaboration.PractitionerActorId], cancellationToken).ConfigureAwait(false))
            .Where(i => i.TenantId == collaboration.TenantId)
            .Select(i => i.Id)
            .ToHashSet();
        if (collaboration.TargetStudioInstructorId is { } target
            && await roster.FindAsync(new StudioInstructorId(target), collaboration.TenantId, cancellationToken).ConfigureAwait(false) is { } targeted)
        {
            instructorIds.Add(targeted.Id);
        }

        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var count = 0;
        foreach (var instructorId in instructorIds)
            count += await slots.CountFutureForInstructorAsync(collaboration.TenantId, instructorId, now, cancellationToken).ConfigureAwait(false);
        return count;
    }

    public async Task<CollaborationDto> GrantPorukaAsync(
        CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GrantPorukaHandler>();
        return await handler.HandleAsync(new GrantPorukaCommand(id, isEmergingTalent, grantedBy), cancellationToken).ConfigureAwait(false);
    }
}
