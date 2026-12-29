// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// ADR-0014 (#2454/#3154): a fresh DI child scope per call, so overlapping calls on one Blazor circuit never
// share the circuit-scoped DbContext.
public sealed class FollowedPractitionersClient : IFollowedPractitionersClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public FollowedPractitionersClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<FollowedPractitionerRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Blockers are already subtracted by the handler (#2643): someone who blocked the student is not offered.
        var followed = await sp.GetRequiredService<GetFollowedActorsHandler>()
            .HandleAsync(new GetFollowedActorsQuery(student), cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0)
            return [];

        // Sequential, not Task.WhenAll: the repositories may share one scoped context (#2953).
        var profiles = sp.GetRequiredService<IPractitionerProfileRepository>();
        var locked = await sp.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        var rows = new List<FollowedPractitionerRow>(followed.Count);
        foreach (var actorId in followed)
        {
            if (locked.Hides(actorId))
                continue;

            var profile = await profiles.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
            if (profile is null || string.IsNullOrWhiteSpace(profile.DisplayName))
                continue;

            // #13732 — a page that is not public keeps the name, so the mark can be taken off, and nothing else.
            rows.Add(profile.IsLinkable
                ? new FollowedPractitionerRow(actorId, profile.DisplayName, profile.Slug.Value, [.. profile.Disciplines.Select(d => d.Name)])
                : new FollowedPractitionerRow(actorId, profile.DisplayName));
        }

        return [.. rows.OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }
}
