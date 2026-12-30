// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// ADR-0014 (#2454/#3154): resolves every handler and repository from a fresh DI child scope per call, so overlapping
// calls on the same Blazor circuit never share (and race on) the one circuit-scoped DbContext. The sheet opens with
// a viewer-state read while the follow toggle may be writing, which is exactly that overlap.
public sealed class CollaborationRecommendationClient : ICollaborationRecommendationClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public CollaborationRecommendationClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<RecommendationViewerState> GetViewerStateAsync(
        PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Sequential, not Task.WhenAll: the repositories may share one scoped context (#2953).
        var followed = await sp.GetRequiredService<IEdgeRepository>()
            .GetFollowedStudiosAsync(viewer, cancellationToken).ConfigureAwait(false);
        var mine = await sp.GetRequiredService<GetMyCollaborationRecommendationsHandler>()
            .HandleAsync(new GetMyCollaborationRecommendationsQuery(viewer), cancellationToken).ConfigureAwait(false);
        var about = mine.Where(r => r.PractitionerId == practitioner).ToList();

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var names = new Dictionary<Guid, string?>();
        foreach (var studioId in followed.Select(s => s.Value).Concat(about.Select(r => r.StudioId)).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(studioId), cancellationToken).ConfigureAwait(false);
            names[studioId] = tenant?.Name;
        }

        var studios = followed
            .Where(s => !string.IsNullOrWhiteSpace(names.GetValueOrDefault(s.Value)))
            .Select(s => new RecommendableStudio(s.Value, names[s.Value]!))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var now = _clock.GetUtcNow();
        var own = about
            .Select(r => new OwnRecommendationRow(
                r.Direction, names.GetValueOrDefault(r.StudioId), OwnRecommendationStatusMapper.Map(r, now), r.RecommendedAtUtc))
            .ToList();

        return new RecommendationViewerState(studios, own);
    }

    public async Task RecommendAsync(
        PlatformActorId recommender,
        RecommendationDirection direction,
        PlatformActorId practitioner,
        TenantId studio,
        string? note,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RecommendCollaborationHandler>()
            .HandleAsync(new RecommendCollaborationCommand(recommender, direction, practitioner, studio, note), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<RecipientRecommendation?> GetForRecipientAsync(
        CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var found = await sp.GetRequiredService<GetRecommendationForRecipientHandler>()
            .HandleAsync(new GetRecommendationForRecipientQuery(recommendationId, viewer), cancellationToken).ConfigureAwait(false);
        if (found is null)
            return null;

        // Sequential: the repositories may share one scoped context (#2953).
        var recommender = await sp.GetRequiredService<IStudentProfileRepository>()
            .FindByActorAsync(found.RecommenderId, cancellationToken).ConfigureAwait(false);
        var studio = await sp.GetRequiredService<ITenantRepository>()
            .FindAsync(new TenantId(found.StudioId), cancellationToken).ConfigureAwait(false);

        return new RecipientRecommendation(
            found.Id,
            found.Direction,
            found.StudioId,
            studio?.Name,
            string.IsNullOrWhiteSpace(recommender?.DisplayName) ? null : recommender.DisplayName,
            found.Note,
            found.RecommendedAtUtc,
            found.PractitionerId.Value,
            studio?.LogoRef);
    }

    public async Task DismissAsync(
        CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DismissCollaborationRecommendationHandler>()
            .HandleAsync(new DismissCollaborationRecommendationCommand(recommendationId, viewer), cancellationToken)
            .ConfigureAwait(false);
    }
}
