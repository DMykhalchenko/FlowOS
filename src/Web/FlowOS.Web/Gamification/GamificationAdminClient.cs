// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Gamification;

// A row of the «Досягнення» cell (#2506): an achievement unlocked in this tenant, with its client's name
// already resolved. The Gamification module knows a ClientId and never a name — CRM owns names — so the
// two reads are composed here, in the Web layer, rather than joined inside either module, which would be
// a cross-module reference (#1904).
public sealed record TenantAchievementView(
    Guid AchievementId,
    Guid ClientId,
    string Type,
    string? ClientDisplayName,
    DateTimeOffset UnlockedAt,
    // #5698 — the client's platform actor, when linked, so the Web layer can resolve their face.
    Guid? ClientActorId = null);

public interface IGamificationAdminClient
{
    // The «Досягнення» cell's window (#2506): every achievement unlocked tenant-wide in [from, to],
    // newest first. The per-client read this client used to expose went with the retired
    // /admin/gamification screen — see docs/ui/pages/admin/gamification/spec.md → "Dropped, on purpose";
    // the module query behind it (GetClientAchievementsQuery) survives for the CRM card that will
    // eventually carry that history.
    Task<IReadOnlyList<TenantAchievementView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

// Each operation resolves its handlers from a fresh DI child scope instead of constructor-injecting them,
// so overlapping calls from a page and its children never share (and race on) the one circuit-scoped
// DbContext — the hazard behind #2453. See ADR-0014, #2454. Migrated as part of this fold: putting the
// surface in the feed puts its reads on the same circuit as the rest of the drum, which is precisely the
// shape that crashes.
public sealed class GamificationAdminClient : IGamificationAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public GamificationAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<TenantAchievementView>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var achievements = await scope.ServiceProvider
            .GetRequiredService<GetTenantAchievementsInWindowQueryHandler>()
            .HandleAsync(new GetTenantAchievementsInWindowQuery(tenantId, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (achievements.Count == 0) return [];

        // One CRM read for the whole window — not one per row.
        var clients = await scope.ServiceProvider
            .GetRequiredService<GetClientsByIdsQueryHandler>()
            .HandleAsync(
                new GetClientsByIdsQuery(tenantId, [.. achievements.Select(a => a.ClientId).Distinct()]),
                cancellationToken)
            .ConfigureAwait(false);

        var namesById = clients.ToDictionary(c => c.Id, c => $"{c.FirstName} {c.LastName}".Trim());
        var actorIdsById = clients.ToDictionary(c => c.Id, c => c.LinkedActorId);

        // UnlockedAt is non-null by construction — the query returns unlocked achievements only — but the
        // DTO's type cannot say so, and a null would coerce to DateTimeOffset.MinValue, pinning the row to
        // the bottom of the drum forever. Drop such a row rather than render a lie about when it happened.
        return achievements
            .Where(a => a.UnlockedAt.HasValue)
            .Select(a => new TenantAchievementView(
                a.Id,
                a.ClientId,
                a.Type,
                namesById.GetValueOrDefault(a.ClientId),
                a.UnlockedAt!.Value,
                actorIdsById.GetValueOrDefault(a.ClientId)))
            .ToList();
    }
}
