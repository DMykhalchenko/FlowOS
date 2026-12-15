// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// #6667 — who a student may address a session proposal to from the calendar: the practitioners they follow.
public sealed record FollowedPractitionerRow(PlatformActorId ActorId, string DisplayName, string? Slug = null, IReadOnlyList<string>? Disciplines = null);

public interface IFollowedPractitionersClient
{
    // Followed actors that have a practitioner profile, by display name. A followed actor without one (a
    // studio-side person, a bare student) is not addressable by a session-interest request and is dropped.
    Task<IReadOnlyList<FollowedPractitionerRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken);
}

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
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var rows = new List<FollowedPractitionerRow>(followed.Count);
        foreach (var actorId in followed)
        {
            var profile = await practitioners.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
            if (profile is not null && !string.IsNullOrWhiteSpace(profile.DisplayName))
                rows.Add(new FollowedPractitionerRow(actorId, profile.DisplayName, profile.Slug, [.. profile.Disciplines.Select(d => d.Name)]));
        }

        return [.. rows.OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }
}
