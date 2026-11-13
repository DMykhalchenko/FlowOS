// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.Gamification;

/// <summary>
/// #7335 (DEC-403) — the «Навчання» read for one signed-in person. In the Web layer because a person is spread over three modules: their
/// platform actor, a CRM client in every studio that knows them (CRM), the plans they are in (LearningPaths); Gamification is told all of it
/// and reads only those subjects' rows. Nothing here takes a person from a request: the caller passes the signed-in actor (D20-A2 — a
/// student sees only their own data).
/// </summary>
/// <remarks>Resolves its handlers per call from a fresh scope (ADR-0014): «Навчання» shares a circuit with other components that read
/// the same DbContexts.</remarks>
public sealed class PersonAchievementsOverviewReader
{
    private readonly IServiceScopeFactory _scopes;

    public PersonAchievementsOverviewReader(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<AchievementsOverviewDto> ReadAsync(PlatformActorId self, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(self, cancellationToken).ConfigureAwait(false);
        var enrollments = await sp.GetRequiredService<IEnrollmentClient>()
            .GetEnrollmentsForActorAsync(self, cancellationToken).ConfigureAwait(false);

        var places = clients.Select(c => RewardOwner.Studio(c.TenantId))
            .Concat(enrollments.Select(e => OwnerOf(e.PlanOwner)))
            .ToList();

        return await sp.GetRequiredService<GetAchievementsOverviewQueryHandler>()
            .HandleAsync(new GetAchievementsOverviewQuery(self, [.. clients.Select(c => c.Id.Value)], places), cancellationToken).ConfigureAwait(false);
    }

    private static RewardOwner OwnerOf(PlanOwner plan) => plan.Kind switch
    {
        PlanOwnerKind.Studio => new RewardOwner(RewardOwnerKind.Studio, plan.Id),
        PlanOwnerKind.Practitioner => new RewardOwner(RewardOwnerKind.Practitioner, plan.Id),
        _ => default,
    };
}
