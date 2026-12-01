// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>One (studio, provider, error code) group as the page shows it — the studio NAME resolved as a
/// decoration, never a dependency, same discipline as <c>NotificationsOperabilityAdminClient</c>: a failed
/// name lookup falls back to the raw id rather than failing a page whose evidence is already in hand.</summary>
public sealed record IntegrationFailureView(
    Guid TenantId, string? StudioName, ExternalProvider Provider, string ErrorCode, int Count, DateTimeOffset LastOccurredAtUtc);

/// <summary>One registered worker's liveness as the page shows it — a direct projection of
/// <see cref="WorkerHeartbeat"/>, computed against "now" once per read so <see cref="IsStale"/> and
/// <see cref="SilenceFor"/> agree with each other for the whole render.</summary>
public sealed record WorkerHeartbeatView(
    string Name, DateTimeOffset? LastRunUtc, DateTimeOffset? LastSuccessUtc, TimeSpan SilenceFor,
    bool IsStale, string? LastError);

/// <summary>
/// #5989's two independent sections — cross-tenant integration failures, and this process's worker
/// heartbeats — composed the same way <c>NotificationsOperabilityAdminClient</c> composes #5988's two: each
/// fetched and failing on its own, so one section's outage never blanks the page. Neither reads a subject,
/// so neither writes an operator audit entry (ADR-0022 §2 — "not audited: queue lists that carry no
/// personal data").
/// </summary>
public interface IPlatformIntegrationsAdminClient
{
    Task<OperabilitySection<IReadOnlyList<IntegrationFailureView>>> GetFailuresAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>> GetWorkerHeartbeatsAsync(CancellationToken cancellationToken);
}

public sealed class IntegrationsOperabilityAdminClient : IPlatformIntegrationsAdminClient
{
    // Fixed window, no picker — the same reasoning /platform/notifications states in full: a window that
    // can move invites "why did this number change" without an obvious cause.
    public static readonly TimeSpan Window = TimeSpan.FromDays(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly TimeProvider _clock;
    private readonly ILogger<IntegrationsOperabilityAdminClient> _logger;

    public IntegrationsOperabilityAdminClient(
        IServiceScopeFactory scopeFactory,
        IWorkerHeartbeatRegistry heartbeats,
        TimeProvider clock,
        ILogger<IntegrationsOperabilityAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _heartbeats = heartbeats;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OperabilitySection<IReadOnlyList<IntegrationFailureView>>> GetFailuresAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var handler = scope.ServiceProvider.GetRequiredService<ListIntegrationFailuresForOperatorHandler>();
            var groups = await handler
                .HandleAsync(new ListIntegrationFailuresForOperatorQuery(now - Window, now), cancellationToken)
                .ConfigureAwait(false);

            var names = await TryResolveStudiosAsync(groups, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<IntegrationFailureView> views = groups
                .Select(g => new IntegrationFailureView(
                    g.TenantId,
                    names.TryGetValue(g.TenantId, out var name) ? name : null,
                    g.Provider, g.ErrorCode, g.Count, g.LastOccurredAtUtc))
                .OrderBy(v => v.StudioName ?? v.TenantId.ToString(), StringComparer.Ordinal)
                .ThenByDescending(v => v.Count)
                // #11449 — the studio NAME is the first key, so two studios of one name must not merge their rows: the tenant id, then the failure itself
                .ThenBy(v => v.TenantId).ThenBy(v => v.Provider).ThenBy(v => v.ErrorCode, StringComparer.Ordinal)
                .ToList();

            return OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok(views);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading cross-tenant integration failures for the platform operability view failed");
            return OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Unknown();
        }
    }

    public Task<OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>> GetWorkerHeartbeatsAsync(
        CancellationToken cancellationToken)
    {
        // IWorkerHeartbeatRegistry.Snapshot() is in-memory process state, not a DbContext-bound read, so
        // ADR-0014's scope-isolation reasoning (built for a Scoped DbContext racing across components on one
        // Blazor Server circuit, #2453) does not apply here — no IServiceScopeFactory scope is needed.
        // Wrapped in the same try/catch as the other section for uniform failure handling even though
        // Snapshot() itself never throws today.
        try
        {
            var now = _clock.GetUtcNow();
            IReadOnlyList<WorkerHeartbeatView> views = _heartbeats.Snapshot()
                .Select(h => new WorkerHeartbeatView(
                    h.Name, h.LastRunUtc, h.LastSuccessUtc, h.SilenceFor(now), h.IsStale(now), h.LastError))
                .ToList();

            return Task.FromResult(OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok(views));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading worker heartbeats for the platform operability view failed");
            return Task.FromResult(OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Unknown());
        }
    }

    private async Task<IReadOnlyDictionary<Guid, string>> TryResolveStudiosAsync(
        IReadOnlyList<IntegrationFailureGroup> groups, CancellationToken cancellationToken)
    {
        var ids = groups.Select(g => g.TenantId).Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            var names = new Dictionary<Guid, string>();
            foreach (var id in ids)
            {
                if (await tenants.FindAsync(new TenantId(id), cancellationToken).ConfigureAwait(false) is { } tenant)
                    names[id] = tenant.Name;
            }

            return names;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Studio names could not be resolved for the integration failures view; rows fall back to ids");
            return new Dictionary<Guid, string>();
        }
    }
}
