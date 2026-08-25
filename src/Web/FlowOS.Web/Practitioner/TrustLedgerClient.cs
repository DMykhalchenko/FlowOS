// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Practitioner;

public interface ITrustLedgerClient
{
    Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RoleTrustBreakdown>> GetTrustByRoleAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #4383 — the relationship-scoped view: viewer must always be the CALLER's own actor (the Web
    // endpoint reads it from claims, never accepts it as a parameter), so this can never become a
    // third-party/anonymous lookup of someone else's trust edge.
    Task<IReadOnlyList<TrustLedgerEntryDto>> GetSharedEdgeAsync(PlatformActorId viewer, PlatformActorId counterpart, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453). Every operation resolves its handlers from a FRESH DI child scope.
//
// Constructor-injected, they came from the CIRCUIT's scope — one DbContext shared by every component on
// screen — so this client racing any neighbour's query threw «A second operation was started on this
// context instance», and /practitioner/settings?active=trust rendered the ErrorBoundary instead of the
// ledger. THE ONLY PLACE A PRACTITIONER CAN SEE THEIR OWN TRUST CRASHED, for every practitioner.
//
// Found by the audit that asked to LOOK at the surface (#2489) — the suite was green throughout, because
// no test renders this body beside its neighbours in one circuit. The allowlist shrinks by one.
public sealed class TrustLedgerClient : ITrustLedgerClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TrustLedgerClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        // IncludeOwnerView — this is the OWN-ledger path: every caller reaches it with an actorId taken
        // from its own claims (TrustLedgerEndpoints, TrustLedgerSettingsBody). It is the one place
        // entitled to the unfloored SignedSum (#4030 / DEC-079 / invariant 7).
        return await scope.ServiceProvider.GetRequiredService<GetTrustLedgerHandler>()
            .HandleAsync(new GetTrustLedgerQuery(actorId, IncludeOwnerView: true), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(actorId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTrustLedgerEntriesHandler>()
            .HandleAsync(new GetTrustLedgerEntriesQuery(actorId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RoleTrustBreakdown>> GetTrustByRoleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTrustByRoleHandler>()
            .HandleAsync(new GetTrustByRoleQuery(actorId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TrustLedgerEntryDto>> GetSharedEdgeAsync(
        PlatformActorId viewer, PlatformActorId counterpart, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetSharedTrustEdgeHandler>()
            .HandleAsync(new GetSharedTrustEdgeQuery(viewer, counterpart), cancellationToken)
            .ConfigureAwait(false);
    }
}
